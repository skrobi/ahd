using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;
using PzlEv.Modules.Import.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Data.Sql;

namespace PzlEv.Modules.Import.Data;

/// <summary>
/// Import w bazie: META_ImportBatch, META_SourceFile, META_SourceFileSeen i dane kanoniczne (CAN_Row – sloty pól
/// parsera). Wersja pliku zapisywana krótkimi transakcjami: wpis „w toku”, dane kanoniczne strumieniowo paczkami
/// (SqlBulkCopy, każda paczka zatwierdzana osobno), kontrola przepływu w bazie i stan „utworzone”; błąd – wiersze
/// i wpis pliku usuwane. Odczyty innych sesji nie czekają na cały plik. Treść pliku nie jest przechowywana.
/// </summary>
public sealed class SqlImportStore(SqlDatabase db) : IImportStore
{
    private readonly string _definitions = db.Table(DbTables.SourceDefinition);
    private readonly string _locations = db.Table(DbTables.SourceLocation);
    private readonly string _batches = db.Table(DbTables.ImportBatch);
    private readonly string _files = db.Table(DbTables.SourceFile);
    private readonly string _seen = db.Table(DbTables.SourceFileSeen);
    private readonly string _canonical = db.Table(DbTables.CanonicalRow);
    private readonly string _balance = db.Table(DbTables.ActualsBalance);
    private readonly string _parsers = db.Table(DbTables.Parser);

    private const string BatchColumns = "BatchId AS Id, StartedAt, FinishedAt, UserName AS [User], Machine, AppVersion, Files, Imported, Skipped, Duplicates, Unrecognized, Errors, Status";

    private const string FileColumns =
        "FileId AS Id, Sha256, Location, FileName, SourceCode, Size, ModifiedAt, FileType, Sheet, Encoding, Delimiter, Columns AS ColumnsJson, Signature, " +
        "DataRows, BatchId, ImportedAt, ImportedBy, CanonicalStatus, CanonicalRows, ParserVersion";

    private const string SeenColumns = "Id, BatchId, Location, FileName, Size, ModifiedAt, Sha256, Decision, SourceCode, DataRows, Description";

    /// <summary>Czas na kontrolę i usunięcie danych dużego pliku (miliony wierszy).</summary>
    private const int LongTimeout = 1800;

    public IReadOnlyList<SourceDefinitionRow> ActiveDefinitions()
    {
        using var connection = db.Open();
        return connection.Query<SqlDefinitionRow>($"SELECT {SqlDefinitionRow.Columns} FROM {_definitions} WHERE SupersededAt IS NULL AND Active = 1 ORDER BY Code")
            .Select(r => r.ToRow()).ToList();
    }

    public ParserRow? ActiveParser(string code)
    {
        using var connection = db.Open();
        return connection.QuerySingleOrDefault<SqlParserRow>(
            $"SELECT {SqlParserRow.Columns} FROM {_parsers} WHERE SupersededAt IS NULL AND Active = 1 AND Code = @code", new { code })?.ToRow();
    }

    public IReadOnlyList<SourceLocationRow> ActiveLocations()
    {
        using var connection = db.Open();
        return connection.Query<SqlLocationRow>($"SELECT {SqlLocationRow.Columns} FROM {_locations} WHERE SupersededAt IS NULL AND Active = 1 ORDER BY Name")
            .Select(r => r.ToRow()).ToList();
    }

    public long BeginBatch(DateTimeOffset at, string user, string machine, string appVersion)
    {
        using var connection = db.Open();
        return connection.ExecuteScalar<long>(
            $"INSERT INTO {_batches} (StartedAt, UserName, Machine, AppVersion, Status) OUTPUT INSERTED.BatchId VALUES (@at, @user, @machine, @appVersion, @status)",
            new { at, user, machine, appVersion, status = ImportBatchStatus.Running });
    }

    public void AbandonRunning(DateTimeOffset at, Func<long, bool> isAlive)
    {
        using var connection = db.Open();
        var dead = connection.Query<long>($"SELECT BatchId FROM {_batches} WHERE Status = @running", new { running = ImportBatchStatus.Running })
            .Where(id => !isAlive(id)).ToList();
        if (dead.Count > 0)
            connection.Execute($"UPDATE {_batches} SET Status = @abandoned, FinishedAt = @at WHERE BatchId IN @dead AND Status = @running",
                new { at, dead, abandoned = ImportBatchStatus.Abandoned, running = ImportBatchStatus.Running });
        // Pliki „w toku” importów, które już nie trwają (awaria aplikacji w trakcie zapisu) – usuwane, wracają do importu.
        var orphans = connection.Query<long>(
            $"""
            SELECT f.FileId FROM {_files} f JOIN {_batches} b ON b.BatchId = f.BatchId
            WHERE f.CanonicalStatus = @inProgress AND b.Status <> @running
            """,
            new { inProgress = CanonicalStatuses.InProgress, running = ImportBatchStatus.Running }).ToList();
        foreach (var fileId in orphans)
            Discard(fileId);
    }

    public IReadOnlyList<string> SourceLocations(IReadOnlySet<string> sources)
    {
        if (sources.Count == 0)
            return [];
        using var connection = db.Open();
        return connection.Query<string>(
            $"""
            SELECT s.Location FROM {_seen} s
            WHERE s.SourceCode IN @codes AND s.Decision IN @settled
            GROUP BY s.Location
            ORDER BY MAX(s.Id) DESC
            """,
            new { codes = sources.ToArray(), settled = FileDecisions.Settled.ToArray() }).ToList();
    }

    public SourceFileSeenRow? LastSettled(string location, string fileName)
    {
        using var connection = db.Open();
        return connection.QuerySingleOrDefault<SeenRow>(
            $"""
            SELECT TOP (1) {SeenColumns} FROM {_seen} s
            WHERE s.FileName = @fileName AND s.Location = @location AND s.Decision IN @settled
              AND EXISTS (SELECT 1 FROM {_files} f WHERE f.Sha256 = s.Sha256)
            ORDER BY s.Id DESC
            """,
            new { location, fileName, settled = FileDecisions.Settled.ToArray() })?.ToRow();
    }

    public SourceFileRow? FindByHash(string sha256)
    {
        using var connection = db.Open();
        return connection.QuerySingleOrDefault<FileRow>($"SELECT {FileColumns} FROM {_files} WHERE Sha256 = @sha256", new { sha256 })?.ToRow();
    }

    public StoredFile? StoreFile(SourceFileRow file, CanonicalData? canonical, Action<string>? stage = null)
    {
        using var connection = db.Open();
        long id;
        try
        {
            // 1) wersja pliku – „w toku” przy danych kanonicznych (odczyty biorą tylko pliki „utworzone”)
            id = connection.ExecuteScalar<long>(
                $"""
                INSERT INTO {_files} (Sha256, Location, FileName, SourceCode, Size, ModifiedAt, FileType, Sheet, Encoding, Delimiter, Columns, Signature,
                    DataRows, BatchId, ImportedAt, ImportedBy, CanonicalStatus, CanonicalRows, ParserVersion)
                OUTPUT INSERTED.FileId
                VALUES (@Sha256, @Location, @FileName, @SourceCode, @Size, @ModifiedAt, @FileType, @Sheet, @Encoding, @Delimiter, @Columns, @Signature,
                    @RowCount, @BatchId, @ImportedAt, @ImportedBy, @CanonicalStatus, @CanonicalRows, @ParserVersion)
                """,
                new
                {
                    file.Sha256, file.Location, file.FileName, file.SourceCode, file.Size, file.ModifiedAt, file.FileType, file.Sheet, file.Encoding,
                    file.Delimiter, Columns = SqlJson.Write(file.Columns), file.Signature, file.RowCount, file.BatchId, file.ImportedAt, file.ImportedBy,
                    CanonicalStatus = canonical is null ? file.CanonicalStatus : CanonicalStatuses.InProgress,
                    CanonicalRows = canonical is null ? file.CanonicalRows : 0,
                    ParserVersion = canonical?.Parser.Version ?? file.ParserVersion,
                });
        }
        catch (SqlException ex) when (SqlDatabase.IsDuplicateKey(ex))
        {
            return null;   // ta sama treść zapisana w międzyczasie (np. przez inną osobę)
        }
        if (canonical is null)
            return new StoredFile(id, 0, new Dictionary<string, decimal>());

        try
        {
            // 2) wiersze paczkami zatwierdzanymi osobno; 3) kontrola w bazie; 4) „utworzone” – plik widoczny dla odczytów
            var parserId = canonical.Parser.ParserId;
            var version = canonical.Parser.Version;
            var balance = BalanceBuilder(connection, file.SourceCode, canonical);
            SqlBulk.InsertInBatches(connection, _canonical, SqlCanonical.BulkColumns(canonical.Fields),
                canonical.Rows.Select(r =>
                {
                    balance?.Add(r.Values);
                    return (object?[])[id, r.RowNumber, parserId, version, .. r.Values];
                }));
            var totals = canonical.Totals();   // błędy treści pliku – wyjątek, wiersze pliku usuwane
            stage?.Invoke("kontrola w bazie (liczba wierszy i sumy)");
            var stored = Verify(connection, id, canonical, totals);
            // 4) zestawienie ACTUALS po Project definition (policzone w trakcie zapisu wierszy – ActualsBalanceBuilder) i
            //    „utworzone” – jedna transakcja: plik widoczny dla odczytów razem z zestawieniem; równoległe importy piszą pod
            //    swoim FileId.
            stage?.Invoke("zestawienie ACTUALS po Project definition");
            using (var transaction = connection.BeginTransaction())
            {
                if (balance is not null)
                {
                    connection.Execute($"DELETE FROM {_balance} WHERE FileId = @id", new { id }, transaction, commandTimeout: LongTimeout);
                    SqlBulk.Insert(connection, transaction, _balance, ActualsBalanceBuilder.Columns, balance.Rows(id));
                }
                stage?.Invoke("zatwierdzanie zapisu");
                var updated = connection.Execute(
                    $"UPDATE {_files} SET DataRows = @rows, CanonicalRows = @rows, CanonicalStatus = @created WHERE FileId = @id AND CanonicalStatus = @inProgress",
                    new { id, rows = totals.Rows, created = CanonicalStatuses.Created, inProgress = CanonicalStatuses.InProgress }, transaction);
                // Wersja pliku usunięta w trakcie zapisu (inny import uznał ten za przerwany) – bez „utworzone”; wiersze pliku usuwa Discard.
                if (updated != 1)
                    throw new InvalidOperationException($"wersja pliku #{id} usunięta w trakcie zapisu przez inny import (import uznany za przerwany) – zapis wycofany");
                transaction.Commit();
            }
            return stored;
        }
        catch
        {
            Discard(id);
            throw;
        }
    }

    /// <summary>
    /// Zestawienie ACTUALS liczone przy zapisie – tylko pliki źródeł parsera ACTUALS (jak w procedurze CAN_BuildActualsBalance,
    /// która zostaje wzorcem do przeliczeń); null – plik bez zestawienia. Teksty grupowane według sortowania bazy.
    /// </summary>
    private ActualsBalanceBuilder? BalanceBuilder(SqlConnection connection, string sourceCode, CanonicalData canonical)
    {
        if (!string.Equals(canonical.Parser.Code, SourceParsers.Actuals, StringComparison.OrdinalIgnoreCase))
            return null;
        var collation = connection.QuerySingleOrDefault<string>(
            $"""
            SELECT CONVERT(NVARCHAR(128), DATABASEPROPERTYEX(DB_NAME(), 'Collation'))
            WHERE EXISTS (SELECT 1 FROM {_definitions} d WHERE d.Code = @sourceCode AND d.Parser = @actuals)
            """, new { sourceCode, actuals = SourceParsers.Actuals });
        return collation is null ? null : new ActualsBalanceBuilder(canonical.Fields, collation);
    }

    /// <summary>Wersja pliku z niedokończonym zapisem: zestawienie, wiersze CAN_Row i wpis pliku usuwane (plik wraca do importu).</summary>
    private void Discard(long fileId)
    {
        using var connection = db.Open();
        connection.Execute($"DELETE FROM {_balance} WHERE FileId = @fileId; DELETE FROM {_canonical} WHERE FileId = @fileId; DELETE FROM {_files} WHERE FileId = @fileId",
            new { fileId }, commandTimeout: LongTimeout);
    }

    /// <summary>Kontrola przepływu w bazie: liczba wierszy i sumy pól liczbowych pliku w CAN_Row = odczytane z pliku.</summary>
    private StoredFile Verify(SqlConnection connection, long fileId, CanonicalData canonical, CanonicalTotals totals)
    {
        var decimals = canonical.Fields.Where(f => f.Type == FieldTypes.Decimal).ToList();
        var sums = string.Concat(decimals.Select((f, i) => $", ISNULL(SUM({SqlCanonical.Slot(f)}), 0) AS S{i}"));
        var row = (IDictionary<string, object>)connection.QuerySingle(
            $"SELECT COUNT_BIG(*) AS Rows{sums} FROM {_canonical} WHERE FileId = @fileId AND ParserId = @parserId",
            new { fileId, parserId = canonical.Parser.ParserId }, commandTimeout: LongTimeout);
        var count = Convert.ToInt32(row["Rows"], CultureInfo.InvariantCulture);
        var stored = decimals.Select((f, i) => (f.Field, Sum: Convert.ToDecimal(row[$"S{i}"], CultureInfo.InvariantCulture)))
            .ToDictionary(s => s.Field, s => s.Sum);
        var differences = decimals
            .Where(f => stored[f.Field] != totals.Sums.GetValueOrDefault(f.Field))
            .Select(f => $", suma {f.Column} {totals.Sums.GetValueOrDefault(f.Field)}/{stored[f.Field]}")
            .ToList();
        if (count != totals.Rows || differences.Count > 0)
            throw new CanonicalFlowException($"dane kanoniczne w bazie niezgodne z plikiem (wiersze {totals.Rows}/{count}{string.Concat(differences)})");
        return new StoredFile(fileId, count, stored);
    }

    public int Withdraw(long batchId, string reason, IReadOnlySet<string>? sources = null)
    {
        using var connection = db.Open();
        var filter = sources is null ? "" : " AND SourceCode IN @codes";
        var codes = sources?.ToArray() ?? [];
        if (sources is { Count: 0 })
            return 0;
        var stored = connection.Query<long>($"SELECT FileId FROM {_files} WHERE BatchId = @batchId{filter}", new { batchId, codes }).ToList();
        foreach (var fileId in stored)
            Discard(fileId);
        connection.Execute(
            $"UPDATE {_seen} SET Decision = @withdrawn, Description = LEFT(Description + @reason, 4000) WHERE BatchId = @batchId AND Decision = @imported{filter}",
            new { batchId, codes, withdrawn = FileDecisions.Withdrawn, imported = FileDecisions.Imported, reason = $" – {reason}" });
        return stored.Count;
    }

    public IReadOnlyList<SourceFileRow> LatestFiles(int count)
    {
        using var connection = db.Open();
        return connection.Query<FileRow>(
                $"""
                SELECT TOP (@count) {FileColumns} FROM (
                    SELECT f.*, ROW_NUMBER() OVER (PARTITION BY f.Location, f.FileName ORDER BY f.ImportedAt DESC, f.FileId DESC) AS rn
                    FROM {_files} f) x
                WHERE x.rn = 1
                ORDER BY x.ImportedAt DESC, x.FileId DESC
                """, new { count }).Select(r => r.ToRow()).ToList();
    }

    public bool DeleteFile(long fileId, string reason)
    {
        if (File(fileId) is not { } file)
            return false;
        Discard(fileId);
        using var connection = db.Open();
        connection.Execute(
            $"UPDATE {_seen} SET Decision = @withdrawn, Description = LEFT(Description + @reason, 4000) WHERE Sha256 = @sha AND Decision = @imported",
            new { sha = file.Sha256, withdrawn = FileDecisions.Withdrawn, imported = FileDecisions.Imported, reason = $" – {reason}" });
        return true;
    }

    public void RecordSeen(SourceFileSeenRow seen)
    {
        using var connection = db.Open();
        connection.Execute(
            $"""
            INSERT INTO {_seen} (BatchId, Location, FileName, Size, ModifiedAt, Sha256, Decision, SourceCode, DataRows, Description)
            VALUES (@BatchId, @Location, @FileName, @Size, @ModifiedAt, @Sha256, @Decision, @SourceCode, @Rows, @Description)
            """,
            seen);
    }

    public void FinishBatch(long batchId, DateTimeOffset at, int files, int imported, int skipped, int duplicates, int unrecognized, int errors, string status)
    {
        using var connection = db.Open();
        connection.Execute(
            $"""
            UPDATE {_batches} SET FinishedAt = @at, Files = @files, Imported = @imported, Skipped = @skipped, Duplicates = @duplicates,
                Unrecognized = @unrecognized, Errors = @errors, Status = @status
            WHERE BatchId = @batchId
            """,
            new { batchId, at, files, imported, skipped, duplicates, unrecognized, errors, status });
    }

    public IReadOnlyList<ImportBatchRow> Batches(int count)
    {
        using var connection = db.Open();
        return connection.Query<BatchRow>($"SELECT TOP (@count) {BatchColumns} FROM {_batches} ORDER BY BatchId DESC", new { count }).Select(r => r.ToRow()).ToList();
    }

    public IReadOnlyList<SourceFileSeenRow> Seen(long batchId)
    {
        using var connection = db.Open();
        return connection.Query<SeenRow>($"SELECT {SeenColumns} FROM {_seen} WHERE BatchId = @batchId ORDER BY Id", new { batchId }).Select(r => r.ToRow()).ToList();
    }

    public SourceFileRow? File(long fileId)
    {
        using var connection = db.Open();
        return connection.QuerySingleOrDefault<FileRow>($"SELECT {FileColumns} FROM {_files} WHERE FileId = @fileId", new { fileId })?.ToRow();
    }

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> CanonicalRows(ParserRow parser, long fileId) =>
        SqlCanonical.Rows(db, parser, fileId);

    private sealed class BatchRow
    {
        public long Id { get; set; }
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public string User { get; set; } = "";
        public string Machine { get; set; } = "";
        public string AppVersion { get; set; } = "";
        public int Files { get; set; }
        public int Imported { get; set; }
        public int Skipped { get; set; }
        public int Duplicates { get; set; }
        public int Unrecognized { get; set; }
        public int Errors { get; set; }
        public string Status { get; set; } = "";

        public ImportBatchRow ToRow() => new(Id, StartedAt, FinishedAt, User, Machine, AppVersion, Files, Imported, Skipped, Duplicates, Unrecognized, Errors, Status);
    }

    private sealed class FileRow
    {
        public long Id { get; set; }
        public string Sha256 { get; set; } = "";
        public string Location { get; set; } = "";
        public string FileName { get; set; } = "";
        public string SourceCode { get; set; } = "";
        public long Size { get; set; }
        public DateTimeOffset ModifiedAt { get; set; }
        public string FileType { get; set; } = "";
        public string? Sheet { get; set; }
        public string? Encoding { get; set; }
        public string? Delimiter { get; set; }
        public string ColumnsJson { get; set; } = "[]";
        public string Signature { get; set; } = "";
        public int DataRows { get; set; }
        public long BatchId { get; set; }
        public DateTimeOffset ImportedAt { get; set; }
        public string ImportedBy { get; set; } = "";
        public string CanonicalStatus { get; set; } = "";
        public int CanonicalRows { get; set; }
        public int? ParserVersion { get; set; }

        public SourceFileRow ToRow() =>
            new(Id, Sha256, Location, FileName, SourceCode, Size, ModifiedAt, FileType, Sheet, Encoding, Delimiter, SqlJson.Strings(ColumnsJson),
                Signature, DataRows, BatchId, ImportedAt, ImportedBy, CanonicalStatus, CanonicalRows, ParserVersion);
    }

    private sealed class SeenRow
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public string Location { get; set; } = "";
        public string FileName { get; set; } = "";
        public long Size { get; set; }
        public DateTimeOffset ModifiedAt { get; set; }
        public string? Sha256 { get; set; }
        public string Decision { get; set; } = "";
        public string? SourceCode { get; set; }
        public int? DataRows { get; set; }
        public string Description { get; set; } = "";

        public SourceFileSeenRow ToRow() => new(Id, BatchId, Location, FileName, Size, ModifiedAt, Sha256, Decision, SourceCode, DataRows, Description);
    }
}
