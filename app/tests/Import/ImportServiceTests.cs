using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Administration.Models;
using PzlEv.Modules.Administration.Services;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Models;
using PzlEv.Modules.Import.Services;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Files;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Import;

/// <summary>Import G1 na danych wzorcowych: decyzje, izolacja błędów, dane kanoniczne i kontrola przepływu.</summary>
public sealed class ImportServiceTests : IDisposable
{
    private readonly TestServices _services = new();
    private readonly string _root = Directory.CreateTempSubdirectory("pzl-ev-import-").FullName;
    private TestDatabase? _database;
    private AppServices _app = null!;
    private SourceConfigService _config = null!;
    private IImportStore _store = null!;
    private ImportService _import = null!;

    /// <summary>
    /// Magazyny testu w bazie testowej z danymi startowymi (migracja 002: definicje ACTUALS_PAF i ACTUALS_CES);
    /// lokalizacja RABIT z presetów wyłączona – testy nie sięgają do SharePoint.
    /// </summary>
    private void Use()
    {
        _database = new TestDatabase(presets: true);
        _app = _services.App(_root, _database.Sql);
        _config = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User), _app.Journal);
        _store = new SqlImportStore(_database.Sql);
        var rabit = Assert.Single(_config.Locations());
        Assert.True(_config.SaveLocation(new LocationInput(rabit.LocationId, rabit.Version, rabit.Name, rabit.Path, Active: false)).Success);
        _import = new ImportService(_store, _app);
    }

    private string ImportFolder => _app.Config.ImportFolder;

    /// <summary>Dane kanoniczne pliku z tabeli parsera ACTUALS.</summary>
    private IReadOnlyList<IReadOnlyDictionary<string, object?>> Canonical(long fileId) => _store.CanonicalRows(_store.ActiveParser(ActualsLayout.Parser)!, fileId);

    private string CopySample(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, name);
        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), target, overwrite: true);
        return target;
    }

    public void Dispose()
    {
        _database?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [SqlFact]
    public void Sample_file_is_imported_with_canonical_data_matching_expected_sums()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");

        var run = _import.Run();

        var result = Assert.Single(run.Files);
        Assert.Equal(FileDecisions.Imported, result.Decision);
        Assert.Equal("ACTUALS_PAF", result.SourceCode);
        Assert.Equal(6, result.Rows);
        Assert.Equal(ImportService.NoRabitLocation, Assert.Single(run.Issues).Message);   // lokalizacja z presetów wyłączona

        var seen = Assert.Single(_store.Seen(run.BatchId));
        var file = _store.FindByHash(seen.Sha256!)!;
        Assert.Equal("utworzone", file.CanonicalStatus);
        Assert.Equal((6, 6), (file.RowCount, file.CanonicalRows));
        var actuals = Canonical(file.Id);
        Assert.Equal(6, actuals.Count);
        Assert.Equal(10574.11m, actuals.Sum(a => (decimal)a["ValueObjCrcy"]!));     // testdata/README.md
        Assert.Equal(2203.12m, actuals.Sum(a => (decimal)a["ValueRepCur"]!));
        Assert.Equal("0051105550", actuals[0]["CostElement"]);
        Assert.Equal(-230.40m, (decimal)actuals[4]["ValueObjCrcy"]!);               // minus na końcu (zapis SAP)
        Assert.Equal(new DateTime(2026, 3, 29), actuals[0]["CreatedOn"]);
        Assert.Equal(("8000123401", "10", "4500012301", "FV/2026/03/011"),
            (actuals[0]["OriginalOrderNumber"], actuals[0]["Item"], actuals[0]["PurchaseOrderNumber"], actuals[0]["InvoiceNumber"]));
        Assert.Null(actuals[0]["PartnerCctr"]);                                     // pole parsera bez kolumny w pliku
        Assert.Equal("zakończony", _store.Batches(1).Single().Status);
        Assert.Contains(_app.Journal.Recent(5), e => e.Message.StartsWith($"Import #{run.BatchId}"));
    }

    [SqlFact]
    public void Second_run_skips_unchanged_files()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        _import.Run();

        var second = _import.Run();

        Assert.Equal(FileDecisions.Skipped, Assert.Single(second.Files).Decision);
    }

    /// <summary>
    /// Wymuszony import jednego pliku (Import RABIT, „Pobierz” przy pliku): plik bez zmian metadanych (ten sam rozmiar i data),
    /// ale z inną treścią – pełny import go pomija, wymuszony pobiera i zapisuje nową wersję; inne pliki lokalizacji nietknięte.
    /// Treść identyczna z zapisaną – duplikat (wersja pliku jedna na treść); brak pliku – błąd importu.
    /// </summary>
    [SqlFact]
    public void Forced_file_import_reads_an_unchanged_file_again_and_only_that_file()
    {
        Use();
        var path = CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        CopySample(ImportFolder, "ACTUALS_CES_01.csv");
        _import.Run();
        var modified = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(path, File.ReadAllText(path).Replace("4 800,00;USD", "4 900,00;USD"));   // ta sama długość
        File.SetLastWriteTimeUtc(path, modified);

        Assert.Equal(FileDecisions.Skipped, _import.Run().Files.Single(f => f.FileName == "ACTUALS_PAF_01.csv").Decision);
        var forced = _import.RunFile("Do_importu", "actuals_paf_01.csv");
        var again = _import.RunFile("Do_importu", "ACTUALS_PAF_01.csv");
        var missing = _import.RunFile("Do_importu", "BRAK.csv");

        var file = Assert.Single(forced.Files);
        Assert.Equal(("ACTUALS_PAF_01.csv", FileDecisions.Imported), (file.FileName, file.Decision));
        Assert.Equal(FileDecisions.Duplicate, Assert.Single(again.Files).Decision);
        Assert.Empty(missing.Files);
        Assert.Contains(missing.Issues, i => i.Message.Contains("BRAK.csv"));
        Assert.Contains(_app.Journal.Recent(10), e => e.Message.Contains("wymuszony import pliku"));
    }

    /// <summary>
    /// Ostatnie dane w bazie i „Usuń” (ekran Import RABIT): najnowsza wersja każdego pliku; usunięcie wersji z danymi
    /// kanonicznymi i zestawieniem ACTUALS – odczyty biorą poprzednią wersję, plik wraca przy kolejnym imporcie; nie w trakcie importu.
    /// </summary>
    [SqlFact]
    public void Deleted_file_version_leaves_database_and_is_imported_again()
    {
        Use();
        var path = CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        _import.Run();
        var first = _store.LatestFiles(10).Single(f => f.FileName == "ACTUALS_PAF_01.csv");
        File.AppendAllText(path, "2DI473;2DI473001003;51105550;x;x;PLN;1,00;PLN;1,00;USD;0,25;0,000;;;;;;;;2026;2026-03-31;3;\r\n");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        _import.Run();

        var latest = _store.LatestFiles(10);
        var second = Assert.Single(latest);   // jedna wersja na plik – najnowsza
        Assert.NotEqual(first.Id, second.Id);
        var other = _services.App(_root, _database!.Sql);   // import u innej osoby
        using (other.Locks.TryAcquire(ImportService.LockName, out _))
            Assert.StartsWith("Nie usunięto – trwa import", _import.DeleteFile(second.Id));

        Assert.Null(_import.DeleteFile(second.Id));

        Assert.Null(_store.File(second.Id));
        Assert.Empty(Canonical(second.Id));
        using var connection = _database.Sql.Open();
        Assert.Equal(0, Dapper.SqlMapper.ExecuteScalar<int>(connection, $"SELECT COUNT(*) FROM {_database.Sql.Table(DbTables.ActualsBalance)} WHERE FileId = @id", new { id = second.Id }));
        Assert.Equal(first.Id, _store.LatestFiles(10).Single(f => f.FileName == "ACTUALS_PAF_01.csv").Id);   // poprzednia wersja
        Assert.Contains(_app.Journal.Recent(10), e => e.Message.StartsWith("Usunięto dane pliku") && e.Message.Contains("/ ACTUALS_PAF_01.csv (wersja #"));
        Assert.StartsWith("Nie usunięto", _import.DeleteFile(second.Id));
        var again = _import.Run().Files.Single(f => f.FileName == "ACTUALS_PAF_01.csv");
        Assert.Equal(FileDecisions.Imported, again.Decision);   // bez zmian w pliku – wraca, bo jego wersji nie ma w bazie
    }

    [SqlFact]
    public void Same_content_under_another_name_is_a_duplicate()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        _import.Run();
        CopySample(ImportFolder, "ACTUALS_PAF_02.csv");

        var run = _import.Run();

        var duplicate = run.Files.Single(f => f.FileName == "ACTUALS_PAF_02.csv");
        Assert.Equal(FileDecisions.Duplicate, duplicate.Decision);
        Assert.Contains("ACTUALS_PAF_01.csv", duplicate.Description);
    }

    /// <summary>
    /// Import RABIT – kompletny zestaw każdego źródła: dwa pliki ACTUALS_PAF, pierwszy zapisany, w drugim błąd wartości – pierwszy wycofany
    /// (decyzja „wycofany”, wersja usunięta z bazy, wraca przy kolejnym imporcie); plik innego źródła (ACTUALS_CES) zostaje.
    /// </summary>
    [SqlFact]
    public void Rabit_import_withdraws_files_of_a_source_whose_set_has_an_error()
    {
        Use();
        var good = CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        File.WriteAllText(Path.Combine(ImportFolder, "ACTUALS_PAF_02.csv"), File.ReadAllText(good).Replace("1 254,51", "abc"));
        File.WriteAllText(Path.Combine(ImportFolder, "ACTUALS_CES_01.csv"), File.ReadAllText(good).Replace("2DI473001001", "2DI473001099"));

        var run = _import.Run();

        Assert.Equal([("ACTUALS_CES_01.csv", FileDecisions.Imported), ("ACTUALS_PAF_01.csv", FileDecisions.Withdrawn), ("ACTUALS_PAF_02.csv", FileDecisions.Error)],
            run.Files.OrderBy(f => f.FileName).Select(f => (f.FileName, f.Decision)));
        Assert.Equal("zakończony z błędami – wycofane źródła niekompletne", _store.Batches(1).Single().Status);
        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Error && i.Message.StartsWith("Wycofano 1 zapisanych plików") && i.Message.Contains("(źródła: ACTUALS_PAF)"));
        var seen = _store.Seen(run.BatchId);
        Assert.Null(_store.FindByHash(seen.Single(f => f.FileName == "ACTUALS_PAF_01.csv").Sha256!));
        Assert.NotNull(_store.FindByHash(seen.Single(f => f.FileName == "ACTUALS_CES_01.csv").Sha256!));

        // Poprawiony drugi plik – kolejny import zapisuje cały zestaw źródła (wycofany plik nie jest pomijany).
        File.WriteAllText(Path.Combine(ImportFolder, "ACTUALS_PAF_02.csv"), File.ReadAllText(good).Replace("2DI473001001", "2DI473001098"));
        var again = _import.Run();
        Assert.Equal(FileDecisions.Imported, again.Files.Single(f => f.FileName == "ACTUALS_PAF_01.csv").Decision);
        Assert.Equal(FileDecisions.Imported, again.Files.Single(f => f.FileName == "ACTUALS_PAF_02.csv").Decision);
    }

    [SqlFact]
    public void Unrecognized_corrupted_and_ignored_files_do_not_stop_the_import()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        File.WriteAllText(Path.Combine(ImportFolder, "RAPORT_NIEZNANY.csv"), "A;B\n1;2\n");
        File.WriteAllBytes(Path.Combine(ImportFolder, "ACTUALS_CES_01.xlsx"), [1, 2, 3, 4, 5]);
        File.WriteAllText(Path.Combine(ImportFolder, "~$ACTUALS_PAF_01.csv"), "blokada Excela");

        var run = _import.Run();

        Assert.Equal(3, run.Files.Count);
        Assert.Equal(FileDecisions.Imported, run.Files.Single(f => f.FileName == "ACTUALS_PAF_01.csv").Decision);
        Assert.Equal(FileDecisions.Unrecognized, run.Files.Single(f => f.FileName == "RAPORT_NIEZNANY.csv").Decision);
        Assert.Equal(FileDecisions.Error, run.Files.Single(f => f.FileName == "ACTUALS_CES_01.xlsx").Decision);
        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Warning && i.Message.Contains("RAPORT_NIEZNANY.csv"));
        Assert.Equal("zakończony z błędami", _store.Batches(1).Single().Status);
        Assert.Contains(_app.Problems.ByReference($"import:{run.BatchId}"), p => p.Level == CheckLevel.Error);
    }

    [SqlFact]
    public void Unavailable_location_is_an_error_and_manual_folder_is_still_imported()
    {
        Use();
        _config.SaveLocation(new LocationInput(null, null, "RABIT test", Path.Combine(_root, "brak-folderu"), Active: true));
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");

        var run = _import.Run();

        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Error && i.Element == "RABIT test" && i.Message.StartsWith("Lokalizacja niedostępna"));
        Assert.Equal(FileDecisions.Imported, Assert.Single(run.Files).Decision);
    }

    [SqlFact]
    public void Unavailable_sharepoint_location_explains_gateway_login()
    {
        Use();
        _config.SaveLocation(new LocationInput(null, null, "RABIT SP", @"\\sp.example.com@SSL\DavWWWRoot\sites\R\Shared Documents\E1", Active: true));

        var run = _import.Run();

        Assert.Contains(run.Issues, i => i.Element == "RABIT SP" && i.Message.StartsWith("Lokalizacja niedostępna") && i.Message.Contains("bramą logowania F5"));
    }

    /// <summary>Postęp zbierany synchronicznie (Progress&lt;T&gt; w aplikacji przekazuje go do wątku UI).</summary>
    private sealed class Collect(Action<ImportProgress>? onReport = null) : IProgress<ImportProgress>
    {
        public List<ImportProgress> Items { get; } = [];

        public void Report(ImportProgress value)
        {
            Items.Add(value);
            onReport?.Invoke(value);
        }
    }

    [SqlFact]
    public void Import_start_is_in_history_and_file_status_changes_during_import()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        string? statusAtStart = null;
        var progress = new Collect(p =>
        {
            if (p.BatchId is not null)
                statusAtStart = _store.Batches(1).Single().Status;
        });

        var run = _import.Run(progress);

        Assert.Equal(ImportBatchStatus.Running, statusAtStart);                   // wpis „w toku” od początku importu
        Assert.Contains(_app.Journal.Recent(5), e => e.Message == $"Import #{run.BatchId} rozpoczęty (PZL\\analityk, {Environment.MachineName})");
        var statuses = progress.Items.Where(p => p.FileName == "ACTUALS_PAF_01.csv").Select(p => p.Status!).ToList();
        Assert.Equal(   // etapy importu pliku na ekranie, potem decyzja
        [
            ImportService.StageDownload, ImportService.StageCheck, ImportService.StageRows, "4/4 kontrola w bazie (liczba wierszy i sumy)",
            "4/4 zestawienie ACTUALS po Project definition", "4/4 zatwierdzanie zapisu", "zaimportowany",
        ], statuses.Select(s => s.Split(" – ")[0].Split(" · ")[0]).Distinct());
        Assert.Contains(statuses, s => s.StartsWith($"{ImportService.StageDownload} – ") && s.Contains(" MB, kopia pliku · "));
        Assert.Contains(statuses, s => s.StartsWith($"{ImportService.StageRows} – 6 wierszy"));
        Assert.Equal("zakończony", _store.Batches(1).Single().Status);
    }

    [SqlFact]
    public void Import_cancelled_while_rows_are_written_leaves_nothing_in_database()
    {
        Use();
        var path = CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        using var cancel = new CancellationTokenSource();
        var progress = new Collect(p =>
        {
            if (p.Status?.StartsWith(ImportService.StageRows) == true)
                cancel.Cancel();   // „Przerwij” w trakcie zapisu wierszy
        });

        var run = _import.Run(progress, cancel.Token);

        Assert.True(run.Cancelled);
        Assert.Empty(run.Files);
        Assert.Null(_store.FindByHash(FileHash.Sha256(File.ReadAllBytes(path))));   // zapis wycofany – kolejny import pobierze plik
        Assert.Equal("przerwany – plik nie zapisany", progress.Items.Last(p => p.FileName == "ACTUALS_PAF_01.csv").Status);
        Assert.Equal("przerwany", _store.Batches(1).Single().Status);
    }

    [SqlFact]
    public void File_in_progress_is_visible_at_once_and_readers_of_files_do_not_wait_for_its_rows()
    {
        Use();
        var path = CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        // Druga sesja blokuje CAN_Row (import czeka przy zapisie wierszy) i czyta META_SourceFile: wpis pliku jest już
        // zatwierdzony („w toku”), więc odczyt nie czeka i nie ma zakleszczenia; odczyty danych pomijają plik „w toku”.
        using var other = _database!.Sql.Open();
        using var transaction = other.BeginTransaction();
        Task<(string Status, int Created)>? reader = null;
        var files = _database.Sql.Table("meta.SourceFile");
        var progress = new Collect(p =>
        {
            if (reader is not null || p.Status?.StartsWith(ImportService.StageCheck) != true)
                return;
            Dapper.SqlMapper.Execute(other, $"SELECT TOP (0) FileId FROM {_database.Sql.Table("can.Row")} WITH (TABLOCKX, HOLDLOCK)", transaction: transaction);
            reader = Task.Run(() =>
            {
                Thread.Sleep(1000);   // import wstawił wpis pliku i czeka na CAN_Row
                var seen = (Dapper.SqlMapper.QuerySingle<string>(other, $"SELECT CanonicalStatus FROM {files}", transaction: transaction, commandTimeout: 5),
                    Dapper.SqlMapper.ExecuteScalar<int>(other, $"SELECT COUNT(*) FROM {files} WHERE CanonicalStatus = N'utworzone'", transaction: transaction, commandTimeout: 5));
                transaction.Commit();
                return seen;
            });
        });

        var run = _import.Run(progress);

        Assert.Equal((CanonicalStatuses.InProgress, 0), reader!.Result);
        Assert.Equal(FileDecisions.Imported, Assert.Single(run.Files).Decision);
        Assert.DoesNotContain(progress.Items, p => p.Status?.Contains("ponowienie") == true);
        var file = _store.FindByHash(FileHash.Sha256(File.ReadAllBytes(path)))!;
        Assert.Equal((CanonicalStatuses.Created, 6), (file.CanonicalStatus, Canonical(file.Id).Count));
    }

    [SqlFact]
    public void Project_sources_import_only_their_files_beside_a_full_import_and_skip_a_file_imported_by_someone_else()
    {
        Use();
        Assert.True(_config.SaveDefinition(new DefinitionInput(null, null, "ACTUALS_PROGRAM1", "ACTUALS_PROGRAM1_", "Koszty programu 1", ActualsLayout.Parser, true)).Success);
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        var program = Path.Combine(ImportFolder, "ACTUALS_PROGRAM1_01.csv");
        File.Copy(Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), program);
        File.AppendAllText(program, "2DI473;2DI473001003;51105550;x;x;PLN;1,00;PLN;1,00;USD;0,25;0,000;;;;;;;;2026;2026-03-31;3;\r\n");
        var other = new TestServices().App(_root, _database!.Sql);   // druga osoba – ten sam folder sieciowy i baza
        using var fullImport = other.Locks.TryAcquire(ImportService.LockName, out _);   // pełny import innej osoby trwa

        var run = _import.Run(sources: new HashSet<string> { "ACTUALS_PROGRAM1" });

        Assert.Null(run.NotStarted);
        var file = Assert.Single(run.Files);
        Assert.Equal(("ACTUALS_PROGRAM1_01.csv", FileDecisions.Imported), (file.FileName, file.Decision));
        Assert.Contains("źródła: ACTUALS_PROGRAM1", _app.Journal.Recent(5)[0].Message);

        using (other.Locks.TryAcquire(ImportService.FileLock(ImportFolder, "ACTUALS_PAF_01.csv"), out _))   // plik importuje teraz ktoś inny
        {
            var busy = Assert.Single(_import.Run(sources: new HashSet<string> { "ACTUALS_PAF" }).Files);
            Assert.Equal(FileDecisions.Skipped, busy.Decision);
            Assert.StartsWith(@"importuje go teraz inny import: PZL\analityk", busy.Description);
        }
        Assert.Equal(FileDecisions.Imported, Assert.Single(_import.Run(sources: new HashSet<string> { "ACTUALS_PAF" }).Files).Decision);
    }

    [SqlFact]
    public void Program_import_with_files_in_one_location_treats_unavailable_location_as_warning()
    {
        Use();
        _config.SaveLocation(new LocationInput(null, null, "RABIT bez dostępu", Path.Combine(_root, "brak-folderu"), Active: true));
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");

        var run = _import.Run(null, default, new HashSet<string> { "ACTUALS_PAF" }, complete: true);

        Assert.Equal(FileDecisions.Imported, Assert.Single(run.Files).Decision);
        Assert.DoesNotContain(run.Issues, i => i.Level == CheckLevel.Error);
        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Warning && i.Element == "RABIT bez dostępu" && i.Message.Contains("Pominięta"));
        Assert.Equal("zakończony", _store.Batches(1).Single().Status);
    }

    [SqlFact]
    public void Program_import_without_files_of_its_source_keeps_unavailable_location_an_error()
    {
        Use();
        _config.SaveLocation(new LocationInput(null, null, "RABIT bez dostępu", Path.Combine(_root, "brak-folderu"), Active: true));
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");

        var run = _import.Run(null, default, new HashSet<string> { "ACTUALS_CES" }, complete: true);

        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Error && i.Element == "RABIT bez dostępu" && i.Message.StartsWith("Lokalizacja niedostępna"));
        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Error && i.Message.StartsWith("Źródło ACTUALS_CES: brak plików"));
    }

    [SqlFact]
    public void Program_import_reads_the_location_of_its_last_files_first_and_skips_the_others()
    {
        Use();
        var rabit = Path.Combine(_root, "rabit");
        Directory.CreateDirectory(rabit);
        _config.SaveLocation(new LocationInput(null, null, "RABIT test", rabit, Active: true));
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        var sources = new HashSet<string> { "ACTUALS_PAF" };
        Assert.Equal(FileDecisions.Imported, Assert.Single(_import.Run(sources: sources).Files).Decision);
        var other = CopySample(rabit, "ACTUALS_PAF_01.csv");   // plik źródła pojawia się też w innej lokalizacji
        File.AppendAllText(other, "2DI473;2DI473001003;51105550;x;x;PLN;1,00;PLN;1,00;USD;0,25;0,000;;;;;;;;2026;2026-03-31;3;\r\n");
        var reports = new List<string>();

        var run = _import.Run(new SyncProgress(p => reports.Add(p.Message)), default, sources, complete: true);

        var file = Assert.Single(run.Files);   // bez zmian w lokalizacji programu – nic do pobrania, RABIT test nie sprawdzany
        Assert.Equal(("Do_importu", FileDecisions.Skipped), (file.Location, file.Decision));
        Assert.Contains(reports, r => r.Contains("pozostałe lokalizacje (RABIT test) nie sprawdzane"));
        Assert.Equal(FileDecisions.Imported, Assert.Single(_import.Run().Files, f => f.Location == "RABIT test").Decision);   // pełny import RABIT – wszystkie lokalizacje
    }

    [Fact]
    public void Program_order_puts_locations_of_its_last_files_first()
    {
        var a = new ImportLocation("A", @"\\s\a", false, "a");
        var b = new ImportLocation("B", @"\\s\b", false, "b");
        var manual = new ImportLocation("Do_importu", @"C:\imp", true, @"C:\imp");

        Assert.Equal(["B", "A", "Do_importu"], ImportService.ProgramOrder([a, b, manual], [@"\\S\B"]).Select(l => l.Name));
        Assert.Equal(["Do_importu", "B", "A"], ImportService.ProgramOrder([a, b, manual], [@"C:\imp", @"\\s\b"]).Select(l => l.Name));
        Assert.Equal(["A", "B", "Do_importu"], ImportService.ProgramOrder([a, b, manual], []).Select(l => l.Name));
    }

    [SqlFact]
    public void Import_of_another_project_during_an_import_does_not_take_over_its_downloader()
    {
        Use();
        Assert.True(_config.SaveDefinition(new DefinitionInput(null, null, "ACTUALS_PROGRAM1", "ACTUALS_PROGRAM1_", "Koszty programu 1", ActualsLayout.Parser, true)).Success);
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        File.Copy(Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), Path.Combine(ImportFolder, "ACTUALS_PROGRAM1_01.csv"));
        // Drugi import (przebieg innego projektu) dostaje pobieranie, które nie zadziała: korzeń pobierania jest plikiem.
        var broken = Path.Combine(_root, "pobieranie-niedostepne");
        File.WriteAllText(broken, "");
        var downloaders = 0;
        var shared = new ImportService(_store, _app, () => new FileDownloader(Interlocked.Increment(ref downloaders) == 1 ? null : broken));
        ImportRunResult? other = null;
        var progress = new SyncProgress(p =>
        {
            if (p.FileName is not null && other is null)   // pierwszy plik pierwszego importu – w tym czasie startuje drugi
                other = shared.Run(sources: new HashSet<string> { "ACTUALS_PAF" });
        });

        var run = shared.Run(progress, sources: new HashSet<string> { "ACTUALS_PROGRAM1" });

        Assert.Equal(FileDecisions.Error, Assert.Single(other!.Files).Decision);
        Assert.Equal(FileDecisions.Imported, Assert.Single(run.Files).Decision);
    }

    /// <summary>
    /// Inny import uznaje trwający za przerwany i usuwa jego plik „w toku” w trakcie zapisu: zapis kończy się błędem
    /// (nie „zaimportowany” bez pliku w bazie), wiersze CAN_Row pliku nie zostają.
    /// </summary>
    [SqlFact]
    public void File_removed_during_its_write_is_an_error_without_orphan_rows()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        long? fileId = null;
        var progress = new SyncProgress(p =>
        {
            if (fileId is not null || p.Status?.Contains("zestawienie ACTUALS") != true)
                return;
            using var connection = _database!.Sql.Open();   // jak SqlImportStore.AbandonRunning innej sesji: wpis pliku usunięty
            fileId = Dapper.SqlMapper.ExecuteScalar<long>(connection,
                $"SELECT FileId FROM {_database.Sql.Table("meta.SourceFile")} WHERE CanonicalStatus = N'w toku'; " +
                $"DELETE FROM {_database.Sql.Table("meta.SourceFile")} WHERE CanonicalStatus = N'w toku'");
        });

        var result = Assert.Single(_import.Run(progress).Files);

        Assert.NotNull(fileId);
        Assert.Equal(FileDecisions.Error, result.Decision);
        Assert.Contains("usunięta w trakcie zapisu", result.Description);
        using var check = _database!.Sql.Open();
        Assert.Equal(0, Dapper.SqlMapper.ExecuteScalar<int>(check, $"SELECT COUNT(*) FROM {_database.Sql.Table("can.Row")} WHERE FileId = @fileId", new { fileId }));
    }

    /// <summary>Postęp wywoływany synchronicznie (Progress&lt;T&gt; wysyła do puli wątków).</summary>
    private sealed class SyncProgress(Action<ImportProgress> report) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => report(value);
    }

    [SqlFact]
    public void File_left_in_progress_by_a_crashed_import_is_removed_with_its_rows()
    {
        Use();
        var path = CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        Assert.Equal(FileDecisions.Imported, Assert.Single(_import.Run().Files).Decision);
        var file = _store.FindByHash(FileHash.Sha256(File.ReadAllBytes(path)))!;
        using (var connection = _database!.Sql.Open())   // awaria aplikacji w trakcie zapisu: import „w toku”, plik „w toku”
            Dapper.SqlMapper.Execute(connection,
                $"UPDATE {_database.Sql.Table("meta.SourceFile")} SET CanonicalStatus = N'w toku' WHERE FileId = @id; " +
                $"UPDATE {_database.Sql.Table("meta.ImportBatch")} SET Status = N'w toku', FinishedAt = NULL WHERE BatchId = @batch",
                new { id = file.Id, batch = file.BatchId });

        _store.AbandonRunning(_services.Clock.Now, id => id == file.BatchId);   // import pliku nadal trwa – nic nie jest usuwane
        Assert.NotNull(_store.File(file.Id));
        _store.AbandonRunning(_services.Clock.Now, _ => false);                 // blokada importu wolna – import nie trwa

        Assert.Null(_store.File(file.Id));
        Assert.Empty(Canonical(file.Id));
        Assert.Equal(ImportBatchStatus.Abandoned, _store.Batches(10).Single(b => b.Id == file.BatchId).Status);
        Assert.Equal(FileDecisions.Imported, Assert.Single(_import.Run().Files).Decision);   // plik wraca do importu
    }

    [SqlFact]
    public void Import_does_not_start_while_another_person_imports()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        var other = new TestServices().App(_root, _database!.Sql);   // druga osoba – ten sam folder sieciowy i baza
        using var lease = other.Locks.TryAcquire(ImportService.LockName, out _);
        Assert.NotNull(lease);

        var run = _import.Run();

        Assert.NotNull(run.NotStarted);
        Assert.StartsWith(@"Import nie rozpoczęty – trwa import: PZL\analityk (", run.NotStarted);
        Assert.Empty(run.Files);
        Assert.Empty(_store.Batches(10));
        Assert.NotNull(_import.RunningImport());
    }

    [SqlFact]
    public void Lock_is_released_after_import_and_unfinished_import_is_marked()
    {
        Use();
        var stale = _store.BeginBatch(_services.Clock.Now, "ktos", "PC1", "test");   // np. awaria aplikacji w trakcie importu

        var run = _import.Run();

        Assert.Null(run.NotStarted);
        Assert.Null(_import.RunningImport());
        Assert.Equal(ImportBatchStatus.Abandoned, _store.Batches(10).Single(b => b.Id == stale).Status);
        Assert.Null(_import.Run().NotStarted);
    }

    [SqlFact]
    public void Same_name_in_two_locations_are_different_files()
    {
        Use();
        var rabit = Path.Combine(_root, "rabit");
        _config.SaveLocation(new LocationInput(null, null, "RABIT test", rabit, Active: true));
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        var other = CopySample(rabit, "ACTUALS_PAF_01.csv");
        File.AppendAllText(other, "2DI473;2DI473001003;51105550;x;x;PLN;1,00;PLN;1,00;USD;0,25;0,000;;;;;;;;2026;2026-03-31;3;\r\n");

        var run = _import.Run();

        Assert.Equal(2, run.Files.Count(f => f.Decision == FileDecisions.Imported));
    }

    [SqlFact]
    public void Longest_prefix_wins()
    {
        Use();
        _config.SaveDefinition(new DefinitionInput(null, null, "ACTUALS", "ACTUALS", "ogólny", SourceParsers.None, true));
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");

        Assert.Equal("ACTUALS_PAF", Assert.Single(_import.Run().Files).SourceCode);
    }

    [SqlFact]
    public void One_definition_with_actuals_asterisk_prefix_imports_all_actuals_files()
    {
        Use();
        // Wszystkie ACTUALS_… jako jedno źródło: istniejące definicje wyłączone, nowa z prefiksem „ACTUALS_*”.
        foreach (var d in _config.Definitions())
            Assert.True(_config.SaveDefinition(new DefinitionInput(d.DefinitionId, d.Version, d.Code, d.Prefix, d.ReportType, d.Parser, Active: false)).Success);
        _config.SaveDefinition(new DefinitionInput(null, null, "ACTUALS", "ACTUALS_*", "Koszty rzeczywiste CES", ActualsLayout.Parser, true));
        CopySample(ImportFolder, "ACTUALS_PAF2_B6_AC1.csv");

        var result = Assert.Single(_import.Run().Files);

        Assert.Equal(FileDecisions.Imported, result.Decision);
        Assert.Equal("ACTUALS", result.SourceCode);
    }

    /// <summary>Zapisuje nową wersję parsera ACTUALS ze zmienionymi polami.</summary>
    private void ChangeActualsParser(Func<ParserField, ParserField> change)
    {
        var parser = _config.Parsers().Single(p => p.Code == ActualsLayout.Parser);
        var saved = _config.SaveParser(new ParserInput(parser.ParserId, parser.Version, parser.Code, parser.Name, parser.Fields.Select(change).ToList(), parser.Active));
        Assert.True(saved.Success, saved.Message + string.Join("; ", saved.Issues.Select(i => i.Message)));
    }

    [SqlFact]
    public void Missing_parser_column_is_an_error_file_is_not_stored_and_is_imported_after_parser_fix()
    {
        Use();
        Directory.CreateDirectory(ImportFolder);
        var lines = File.ReadAllLines(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"));
        File.WriteAllLines(Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), lines.Select(l => l[..l.LastIndexOf(';')]));   // bez Invoice Number

        var first = _import.Run();

        Assert.Equal(FileDecisions.Error, Assert.Single(first.Files).Decision);
        Assert.Contains(first.Issues, i => i.Level == CheckLevel.Error && i.Message.Contains("brak kolumn parsera ACTUALS: Invoice Number") && i.Message.Contains("nie zapisany w bazie"));
        Assert.Null(_store.FindByHash(Assert.Single(_store.Seen(first.BatchId)).Sha256!));   // ani plik, ani wiersze surowe
        Assert.Equal(ImportService.WillImport, Assert.Single(_import.Check().Files).Note);   // nie jest „bez zmian”

        ChangeActualsParser(f => f.Field == "InvoiceNumber" ? f with { Column = "" } : f);   // pole przestaje być czytane z pliku
        var second = _import.Run();   // ten sam plik, te same metadane – pobrany ponownie

        Assert.Equal(FileDecisions.Imported, Assert.Single(second.Files).Decision);
        var file = _store.FindByHash(Assert.Single(_store.Seen(second.BatchId)).Sha256!)!;
        Assert.Equal("utworzone", file.CanonicalStatus);
        Assert.Equal(6, Canonical(file.Id).Count);
        Assert.All(Canonical(file.Id), r => Assert.Null(r["InvoiceNumber"]));
    }

    [SqlFact]
    public void Completed_import_resolves_problems_of_earlier_imports_and_cancelled_import_does_not()
    {
        Use();
        Directory.CreateDirectory(ImportFolder);
        var lines = File.ReadAllLines(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"));
        File.WriteAllLines(Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), lines.Select(l => l[..l.LastIndexOf(';')]));   // bez Invoice Number
        var first = _import.Run();
        var firstProblems = _app.Problems.ByReference(ImportBatchRow.ProblemReference(first.BatchId));
        Assert.Contains(firstProblems, p => p.Level == CheckLevel.Error && p.Message.Contains("brak kolumn parsera"));

        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            Assert.True(_import.Run(cancellation: cts.Token).Cancelled);
        }
        Assert.All(_app.Problems.ByReference(ImportBatchRow.ProblemReference(first.BatchId)), p => Assert.False(p.Resolved));   // przerwany – bez zmian

        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), overwrite: true);   // poprawiony plik
        var fixedRun = _import.Run();

        Assert.Equal(FileDecisions.Imported, Assert.Single(fixedRun.Files).Decision);
        Assert.All(_app.Problems.ByReference(ImportBatchRow.ProblemReference(first.BatchId)), p =>
        {
            Assert.True(p.Resolved);
            Assert.Equal((_services.User.Account, $"nieaktualny – stan z importu #{fixedRun.BatchId}"), (p.ResolvedBy, p.Resolution));
        });
        Assert.All(_app.Problems.Open(), p => Assert.Equal(ImportBatchRow.ProblemReference(fixedRun.BatchId), p.Reference));   // tylko bieżący stan
    }

    [SqlFact]
    public void Extra_column_in_file_is_imported_raw_only()
    {
        Use();
        Directory.CreateDirectory(ImportFolder);
        var lines = File.ReadAllLines(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"));
        File.WriteAllLines(Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), lines.Select((l, i) => (i == 0 ? "Dodatkowa;" : "x;") + l));

        var result = Assert.Single(_import.Run().Files);

        Assert.Equal(FileDecisions.Imported, result.Decision);
        Assert.EndsWith("kolumny spoza parsera (niezapisane): Dodatkowa", result.Description);
    }

    [SqlFact]
    public void Value_type_error_is_an_error_with_row_number_and_file_is_not_stored()
    {
        Use();
        Directory.CreateDirectory(ImportFolder);
        var lines = File.ReadAllLines(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"));
        lines[3] = lines[3].Replace("2 400,00;PLN;2 400,00", "2 400,00;PLN;dwa tysiące");
        File.WriteAllLines(Path.Combine(ImportFolder, "ACTUALS_PAF_01.csv"), lines);

        var run = _import.Run();

        var result = Assert.Single(run.Files);
        Assert.Equal(FileDecisions.Error, result.Decision);
        Assert.Equal("1 błędów wartości – nie zapisany", result.Description);
        Assert.Contains(run.Issues, i => i.Message.StartsWith("Value in Obj. Crcy: 'dwa tysiące'") && i.Element!.EndsWith("wiersz danych 3"));
        Assert.Null(_store.FindByHash(Assert.Single(_store.Seen(run.BatchId)).Sha256!));
    }

    [SqlFact]
    public void Source_with_parser_created_in_application_is_imported_without_table_changes()
    {
        Use();
        var parserSaved = _config.SaveParser(new ParserInput(null, null, "KOSZTY", "Koszty – skrót",
        [
            new("Wbs", "WBS Element", FieldTypes.Text, 50, Required: true), new("Pln", "Value in Obj. Crcy", FieldTypes.Decimal),
            new("Rok", "Fiscal Year", FieldTypes.Integer),
        ], true));
        Assert.True(parserSaved.Success, parserSaved.Message);
        Assert.True(_config.SaveDefinition(new DefinitionInput(null, null, "SKROT", "SKROT_", "test", "KOSZTY", true)).Success);
        CopySample(ImportFolder, "SKROT_01.csv");

        var run = _import.Run();

        Assert.Equal(FileDecisions.Imported, Assert.Single(run.Files).Decision);
        var rows = _store.CanonicalRows(_store.ActiveParser("KOSZTY")!, _store.FindByHash(Assert.Single(_store.Seen(run.BatchId)).Sha256!)!.Id);
        Assert.Equal(6, rows.Count);
        Assert.Equal(["FileId", "RowNumber", "ParserVersion", "Wbs", "Pln", "Rok"], rows[0].Keys);
        Assert.Equal(10574.11m, rows.Sum(r => (decimal)r["Pln"]!));
    }

    [SqlFact]
    public void Canonical_data_not_matching_file_in_database_rolls_back_whole_file()
    {
        Use();
        var parser = _store.ActiveParser(ActualsLayout.Parser)!;
        var fields = parser.Fields.Where(f => f.Field is "WbsElement" or "ValueObjCrcy").ToList();
        var batch = _store.BeginBatch(_services.Clock.Now, @"PZL\test", "PC-1", "0.16.0");
        SourceFileRow FileRow(char hash) => new(0, new string(hash, 64), "RABIT", $"ACTUALS_PAF_{hash}.csv", "ACTUALS_PAF", 10, _services.Clock.Now, "csv", null,
            "utf-8", ";", ["WBS Element", "Value in Obj. Crcy"], "sygnatura", 2, batch, _services.Clock.Now, @"PZL\test", "", 0, null);
        CanonicalRow[] rows = [new(1, ["A.1", 10.5m]), new(2, ["A.2", 5m])];
        int Count(string table)
        {
            using var connection = _database!.Sql.Open();
            return Dapper.SqlMapper.ExecuteScalar<int>(connection, $"SELECT COUNT(*) FROM {_database.Sql.Table(table)}");
        }

        var stages = new List<string>();

        var error = Assert.Throws<CanonicalFlowException>(() => _store.StoreFile(FileRow('a'),
            new CanonicalData(parser, fields, rows, () => new CanonicalTotals(2, new Dictionary<string, decimal> { ["ValueObjCrcy"] = 16m }))));
        Assert.Throws<ContentRejectedException>(() => _store.StoreFile(FileRow('c'),
            new CanonicalData(parser, fields, rows, () => throw new ContentRejectedException("błędy wartości"))));
        var stored = _store.StoreFile(FileRow('b'),
            new CanonicalData(parser, fields, rows, () => new CanonicalTotals(2, new Dictionary<string, decimal> { ["ValueObjCrcy"] = 15.5m })), stages.Add)!;

        Assert.StartsWith("dane kanoniczne w bazie niezgodne z plikiem (wiersze 2/2, suma Value in Obj. Crcy 16/15", error.Message);
        Assert.Null(_store.FindByHash(new string('a', 64)));   // plik, treść i wiersze wycofane razem
        Assert.Null(_store.FindByHash(new string('c', 64)));   // błędy treści wykryte po przesłaniu wierszy – też wycofane
        Assert.Equal(["kontrola w bazie (liczba wierszy i sumy)", "zestawienie ACTUALS po Project definition", "zatwierdzanie zapisu"], stages);
        Assert.Equal((2, 2), (_store.File(stored.FileId)!.RowCount, _store.File(stored.FileId)!.CanonicalRows));
        Assert.Equal((2, 15.5m), (stored.CanonicalRows, stored.Sums["ValueObjCrcy"]));
        Assert.Equal(2, Count("can.Row"));
        Assert.Equal(2, Count("can.ActualsBalance"));   // zestawienie tylko zapisanego pliku (wycofane – bez zestawienia)
        Assert.Equal(["A.1", "A.2"], _store.CanonicalRows(parser, stored.FileId).Select(r => r["WbsElement"]));
    }

    [SqlFact]
    public void Required_field_empty_in_a_row_is_an_error_and_file_is_not_stored()
    {
        Use();
        ChangeActualsParser(f => f.Field == "PartnerObject" ? f with { Required = true } : f);
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");   // Partner object pusty w części wierszy

        var run = _import.Run();

        Assert.Equal(FileDecisions.Error, Assert.Single(run.Files).Decision);
        Assert.Contains(run.Issues, i => i.Message == "Partner object: pole wymagane");
        Assert.Null(_store.FindByHash(Assert.Single(_store.Seen(run.BatchId)).Sha256!));
    }

    [SqlFact]
    public void Inactive_parser_is_an_error_and_file_is_not_stored()
    {
        Use();
        var parser = _config.Parsers().Single(p => p.Code == ActualsLayout.Parser);
        Assert.True(_config.SaveParser(new ParserInput(parser.ParserId, parser.Version, parser.Code, parser.Name, parser.Fields, Active: false)).Success);
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");

        var run = _import.Run();

        Assert.Equal(FileDecisions.Error, Assert.Single(run.Files).Decision);
        Assert.Contains(run.Issues, i => i.Message.Contains("parser ACTUALS definicji ACTUALS_PAF nie istnieje albo jest nieaktywny"));
        Assert.Null(_store.FindByHash(Assert.Single(_store.Seen(run.BatchId)).Sha256!));
    }

    [SqlFact]
    public void Excel_file_with_numeric_cells_is_imported()
    {
        Use();
        Directory.CreateDirectory(ImportFolder);
        var sample = TabularFileReader.Read(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"));
        var rows = sample.Rows.Select(r => (IReadOnlyList<object?>)r.Select((v, i) =>
            i is 6 or 8 or 10 or 11 && PolishNumber.TryParse(v, out var d) ? d : (object?)v).ToList());
        ExcelTableWriter.Write(Path.Combine(ImportFolder, "ACTUALS_PAF_01.xlsx"), "Sheet1", sample.Headers, rows);

        var run = _import.Run();

        var file = _store.FindByHash(Assert.Single(_store.Seen(run.BatchId)).Sha256!)!;
        Assert.DoesNotContain(run.Issues, i => i.Message != ImportService.NoRabitLocation);
        Assert.Equal(2203.12m, Canonical(file.Id).Sum(a => (decimal)a["ValueRepCur"]!));
    }

    [SqlFact]
    public void Cancelled_import_stops_and_is_marked()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var run = _import.Run(cancellation: cts.Token);

        Assert.True(run.Cancelled);
        Assert.Empty(run.Files);
        Assert.Equal("przerwany", _store.Batches(1).Single().Status);
    }

    [SqlFact]
    public void Check_shows_access_files_recognition_and_subfolders_without_importing()
    {
        Use();
        var rabit = Path.Combine(_root, "rabit");
        _config.SaveLocation(new LocationInput(null, null, "RABIT test", rabit, Active: true));
        CopySample(rabit, "ACTUALS_PAF2_B6_AC1.csv");
        File.WriteAllText(Path.Combine(rabit, "RAPORT_NIEZNANY.csv"), "A;B\n1;2\n");
        File.WriteAllText(Path.Combine(rabit, "~$ACTUALS_PAF2_B6_AC1.csv"), "blokada Excela");
        Directory.CreateDirectory(Path.Combine(rabit, "Archiwum"));

        var check = _import.Check();

        var location = check.Locations.Single(l => l.Name == "RABIT test");
        Assert.True(location.Accessible);
        Assert.Equal(rabit, location.Path);
        Assert.Contains("plików 2, pasujących do definicji 1 (najnowszy z ", location.Status);
        Assert.Contains("pominiętych tymczasowych 1", location.Status);
        Assert.Contains("Archiwum", location.Status);
        Assert.True(check.Locations.Single(l => l.Name == "Do_importu").Accessible);
        Assert.DoesNotContain(check.Locations, l => l.Name == "RABIT");
        var actuals = check.Files.Single(f => f.FileName == "ACTUALS_PAF2_B6_AC1.csv");
        Assert.StartsWith("ACTUALS_PAF", actuals.Recognition);
        Assert.Equal("zostanie zaimportowany", actuals.Note);
        Assert.True(actuals.Matches);
        var unknown = check.Files.Single(f => f.FileName == "RAPORT_NIEZNANY.csv");
        Assert.Equal("nierozpoznany", unknown.Recognition);
        Assert.False(unknown.Matches);
        Assert.Empty(_store.Batches(10));                               // sprawdzenie niczego nie importuje
    }

    [SqlFact]
    public void Check_reports_missing_rabit_location_unavailable_folder_and_unchanged_files()
    {
        Use();
        CopySample(ImportFolder, "ACTUALS_PAF_01.csv");
        Assert.Contains(_import.Check().Locations, l => l.Name == "RABIT" && !l.Accessible && l.Status == ImportService.NoRabitLocation);
        _import.Run();
        _config.SaveLocation(new LocationInput(null, null, "RABIT test", Path.Combine(_root, "brak-folderu"), Active: true));

        var check = _import.Check();

        var location = check.Locations.Single(l => l.Name == "RABIT test");
        Assert.False(location.Accessible);
        Assert.StartsWith("BRAK DOSTĘPU", location.Status);
        Assert.Equal(ImportService.WillSkip, Assert.Single(check.Files).Note);
    }

    [SqlFact]
    public void Files_only_in_subfolders_are_reported()
    {
        Use();
        var rabit = Path.Combine(_root, "rabit");
        _config.SaveLocation(new LocationInput(null, null, "RABIT test", rabit, Active: true));
        CopySample(Path.Combine(rabit, "2026"), "ACTUALS_PAF_01.csv");

        var run = _import.Run();

        Assert.Empty(run.Files);
        Assert.Contains(run.Issues, i => i.Level == CheckLevel.Warning && i.Element == "RABIT test" && i.Message.Contains("podfoldery: 2026"));
    }
}
