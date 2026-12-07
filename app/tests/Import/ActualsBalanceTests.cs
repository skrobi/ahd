using Dapper;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Sources;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Import;

/// <summary>
/// Zestawienie ACTUALS liczone przy zapisie pliku (ActualsBalanceBuilder, migracja 065) = wynik procedury
/// CAN_BuildActualsBalance (wzorzec) dla tych samych wierszy – grupy, nazwa, sumy, puste kwoty i daty, teksty jak w bazie
/// (spacje końcowe, wielkość liter); plik źródła spoza definicji ACTUALS – bez zestawienia (jak w procedurze).
/// </summary>
public sealed class ActualsBalanceTests : IDisposable
{
    private readonly TestServices _services = new();
    private TestDatabase? _database;

    private const string BalanceColumns =
        "ProjectDefinition, WbsElement, CostElement, CostElementName, PartnerObjectClass, PartnerObject, FiscalYear, Period, ObjectCurrency, " +
        "ReportCurrency, TransactionCurrency, ValueObjCrcy, ValueRepCur, ValueTranCurr, TotalQuantity, Rows, LastCreatedOn";

    [SqlFact]
    public void Balance_from_import_equals_procedure_result()
    {
        _database = new TestDatabase(presets: true);
        var store = new SqlImportStore(_database.Sql);
        var parser = store.ActiveParser(SourceParsers.Actuals)!;
        var fields = parser.Fields;
        var d1 = new DateTime(2026, 3, 2);
        var d2 = new DateTime(2026, 3, 20);
        Dictionary<string, object?>[] data =
        [
            Row("P1", "P1.01", "51105550", "Delegacje", 10.5m, 2m, d1),
            Row("P1", "p1.01", "51105550 ", "delegacje krajowe", 4.25m, 1m, d2),   // ta sama grupa: wielkość liter, spacja końcowa
            Row("P1", "P1.01", "51105550", null, -0.75m, null, null),
            Row("P1", "P1.01", "51105550", "Delegacje", 1m, 0m, d1, period: 4),      // inny okres
            Row("P1", "P1.01", "61000000", "Materiały", null, null, d1),           // kwoty puste – sumy NULL
            Row("P1", null, "61000000", "Materiały", 3m, 1m, null),                // bez WBS
            Row("P2", "P2.07", "51105550", "Delegacje", 100m, 5m, d2, partner: "VENDOR1"),
            Row("P2", "P2.07", "51105550", "Delegacje", 0.125m, 0m, d1, partner: "VENDOR1", currency: "USD"),
        ];
        var rows = data.Select((r, i) => new CanonicalRow(i + 1, fields.Select(f => Value(f, r)).ToArray())).ToList();
        var sums = fields.Where(f => f.Type == FieldTypes.Decimal)
            .ToDictionary(f => f.Field, f => data.Sum(r => r.GetValueOrDefault(f.Field) as decimal? ?? 0m));
        var batch = store.BeginBatch(_services.Clock.Now, @"PZL\test", "PC-1", "0.69.0");
        var stored = store.StoreFile(File("ACTUALS_PAF", 'a', batch, rows.Count),
            new CanonicalData(parser, fields, rows, () => new CanonicalTotals(rows.Count, sums)))!;

        var fromImport = Balance(stored.FileId);
        using (var connection = _database.Sql.Open())
            connection.Execute(_database.Sql.Table(DbTables.BuildActualsBalance), new { FileId = stored.FileId }, commandType: System.Data.CommandType.StoredProcedure);
        var fromProcedure = Balance(stored.FileId);

        Assert.Equal(6, fromImport.Count);
        Assert.Equal(fromProcedure, fromImport);
        var merged = fromImport.Single(r => r.StartsWith("P1|P1.01|51105550|DELEGACJE KRAJOWE|") && r.Contains("|2026|3|"));
        Assert.EndsWith("|3|2026-03-20", merged);                                                                         // 3 wiersze, najnowsza data
        Assert.Contains("|14.00000000|", merged);                                                                          // 10.5 + 4.25 − 0.75
        Assert.Contains("|∅|∅|∅|∅|1|2026-03-02", fromImport.Single(r => r.Contains("|61000000|") && r.StartsWith("P1|P1.01|")));
    }

    [SqlFact]
    public void File_of_source_outside_actuals_has_no_balance()
    {
        _database = new TestDatabase(presets: true);
        var store = new SqlImportStore(_database.Sql);
        var parser = store.ActiveParser(SourceParsers.Actuals)!;
        var row = Row("P1", "P1.01", "51105550", "Delegacje", 1m, 1m, null);
        var rows = new List<CanonicalRow> { new(1, parser.Fields.Select(f => Value(f, row)).ToArray()) };
        var sums = parser.Fields.Where(f => f.Type == FieldTypes.Decimal).ToDictionary(f => f.Field, f => row.GetValueOrDefault(f.Field) as decimal? ?? 0m);
        var batch = store.BeginBatch(_services.Clock.Now, @"PZL\test", "PC-1", "0.69.0");

        var stored = store.StoreFile(File("KOSZTY_INNE", 'b', batch, 1), new CanonicalData(parser, parser.Fields, rows, () => new CanonicalTotals(1, sums)))!;

        Assert.Equal(1, stored.CanonicalRows);
        Assert.Empty(Balance(stored.FileId));
    }

    private static Dictionary<string, object?> Row(string pd, string? wbs, string ce, string? name, decimal? value, decimal? quantity, DateTime? created,
        int period = 3, string? partner = null, string currency = "PLN") => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ProjectDefinition"] = pd, ["WbsElement"] = wbs, ["CostElement"] = ce, ["CostElementName"] = name, ["PartnerObject"] = partner,
        ["FiscalYear"] = 2026, ["Period"] = period, ["ObjectCurrency"] = "PLN", ["ReportCurrency"] = "USD", ["TransactionCurrency"] = currency,
        ["ValueObjCrcy"] = value, ["ValueRepCur"] = value / 4, ["ValueTranCurr"] = value, ["TotalQuantity"] = quantity, ["CreatedOn"] = created,
    };

    /// <summary>Wartość pola w typie pola parsera (tekst, liczba, data).</summary>
    private static object? Value(ParserField field, Dictionary<string, object?> row) =>
        row.GetValueOrDefault(field.Field) is not { } value ? null : field.Type switch
        {
            FieldTypes.Decimal => Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture),
            FieldTypes.Integer => Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture),
            FieldTypes.Date => (DateTime)value,
            _ => value is DateTime d ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
        };

    private SourceFileRow File(string source, char hash, long batch, int rows) =>
        new(0, new string(hash, 64), "RABIT", $"{source}_{hash}.csv", source, 10, _services.Clock.Now, "csv", null, "utf-8", ";", ["WBS Element"],
            "sygnatura", rows, batch, _services.Clock.Now, @"PZL\test", "", 0, null);

    /// <summary>Wiersze zestawienia pliku jako tekst (teksty wielkimi literami bez spacji końcowych – reprezentant grupy jest dowolny), posortowane.</summary>
    private List<string> Balance(long fileId)
    {
        using var connection = _database!.Sql.Open();
        return connection.Query($"SELECT {BalanceColumns} FROM {_database.Sql.Table(DbTables.ActualsBalance)} WHERE FileId = @fileId", new { fileId })
            .Select(r => string.Join("|", ((IDictionary<string, object?>)r).Values.Select(v => v switch
            {
                null => "∅",
                string s => s.TrimEnd(' ').ToUpperInvariant(),
                decimal d => d.ToString("F8", System.Globalization.CultureInfo.InvariantCulture),
                DateTime d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)!,
            })))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    public void Dispose() => _database?.Dispose();
}
