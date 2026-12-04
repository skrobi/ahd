using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Administration.Models;
using PzlEv.Modules.Administration.Services;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Services;
using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Utils.Data;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Import;

/// <summary>
/// Procedura CAN_LatestImport (migracja 011): dane kanoniczne parsera z najnowszej wersji każdego pliku, pola parsera
/// pod własnymi nazwami; import w kilku partiach, stan na moment, filtr źródła.
/// </summary>
public sealed class LatestImportProcedureTests : IDisposable
{
    private const string ExtraRow = "2DI473;2DI473001003;51105550;x;x;PLN;1,00;PLN;1,00;USD;0,25;0,000;;;;;;;;2026;2026-03-31;3;\r\n";

    private readonly TestServices _services = new();
    private readonly string _root = Directory.CreateTempSubdirectory("pzl-ev-latest-").FullName;
    private TestDatabase? _database;
    private AppServices _app = null!;
    private ImportService _import = null!;

    private void Use()
    {
        _database = new TestDatabase(presets: true);
        _app = _services.App(_root, _database.Sql);
        var config = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User), _app.Journal);
        var rabit = Assert.Single(config.Locations());
        Assert.True(config.SaveLocation(new LocationInput(rabit.LocationId, rabit.Version, rabit.Name, rabit.Path, Active: false)).Success);
        _import = new ImportService(new SqlImportStore(_database.Sql), _app);
    }

    /// <summary>Plik wzorcowy (6 wierszy) pod nazwą; extra – dopisane wiersze; modified – data raportu.</summary>
    private void Write(string name, int extra, DateTime modified)
    {
        Directory.CreateDirectory(_app.Config.ImportFolder);
        var target = Path.Combine(_app.Config.ImportFolder, name);
        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), target, overwrite: true);
        for (var i = 0; i < extra; i++)
            File.AppendAllText(target, ExtraRow);
        File.SetLastWriteTimeUtc(target, modified);
    }

    private List<IDictionary<string, object?>> Latest(string parser, string? sourceCode = null, DateTimeOffset? asOf = null, string? project = null)
    {
        using var connection = _database!.Sql.Open();
        return connection.Query(_database.Sql.Table("can.LatestImport"), new { Parser = parser, SourceCode = sourceCode, AsOf = asOf, Project = project },
                commandType: CommandType.StoredProcedure)
            .Select(r => (IDictionary<string, object?>)r)
            .ToList();
    }

    public void Dispose()
    {
        _database?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [SqlFact]
    public void Actuals_files_show_rabit_report_date_import_and_check_without_changes()
    {
        Use();
        var store = new PzlEv.Modules.Projects.Data.SqlProjectStore(_database!.Sql, _services.Clock, _services.User);
        Assert.Empty(store.ActualsFiles());

        var report = new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc);
        Write("ACTUALS_PAF_01.csv", 0, report);
        _import.Run();
        var imported = Assert.Single(store.ActualsFiles());
        Assert.Equal(("ACTUALS_PAF_01.csv", new DateTimeOffset(report)), (imported.FileName, imported.ReportAt.ToUniversalTime()));
        Assert.Equal(imported.ReportAt, imported.DataAt);

        // RABIT wygenerował raport ponownie z tą samą treścią – import go pomija, ale dane są aktualne na nowszą datę.
        _services.Clock.Advance(TimeSpan.FromDays(1));
        var rerun = report.AddDays(1);
        Write("ACTUALS_PAF_01.csv", 0, rerun);
        _import.Run();
        var checkedFile = Assert.Single(store.ActualsFiles());
        Assert.Equal(new DateTimeOffset(report), checkedFile.ReportAt.ToUniversalTime());       // dane w bazie – z pierwszego importu
        Assert.Equal(new DateTimeOffset(rerun), checkedFile.DataAt.ToUniversalTime());          // aktualne na datę ponownego raportu
        Assert.True(checkedFile.LastCheck > checkedFile.ImportedAt);
        Assert.Contains("sprawdzony", new PzlEv.Modules.Projects.Models.ActualsFreshness([checkedFile]).Details);
    }

    [SqlFact]
    public void Returns_newest_version_of_each_file_across_import_batches_with_parser_field_names()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        var first = _import.Run();
        DateTimeOffset afterFirst;
        using (var connection = _database!.Sql.Open())
            afterFirst = connection.ExecuteScalar<DateTimeOffset>($"SELECT MAX(ImportedAt) FROM {_database.Sql.Table("meta.SourceFile")}");
        _services.Clock.Advance(TimeSpan.FromHours(1));

        Write("ACTUALS_PAF_01.csv", 1, new DateTime(2026, 10, 7, 23, 0, 0, DateTimeKind.Utc));   // nowa wersja – partia nocna 1
        var second = _import.Run();
        Write("ACTUALS_PAF_02.csv", 2, new DateTime(2026, 10, 7, 23, 30, 0, DateTimeKind.Utc));  // inny plik – partia nocna 2
        var third = _import.Run();

        var rows = Latest("ACTUALS");

        Assert.Equal(7 + 8, rows.Count);
        Assert.Equal(7, rows.Count(r => (string)r["FileName"]! == "ACTUALS_PAF_01.csv"));
        Assert.All(rows.Where(r => (string)r["FileName"]! == "ACTUALS_PAF_01.csv"), r => Assert.Equal(second.BatchId, (long)r["BatchId"]!));
        Assert.All(rows.Where(r => (string)r["FileName"]! == "ACTUALS_PAF_02.csv"), r => Assert.Equal(third.BatchId, (long)r["BatchId"]!));
        Assert.All(rows, r => Assert.Equal("ACTUALS_PAF", r["SourceCode"]));
        Assert.Contains("ValueObjCrcy", rows[0].Keys);                                             // pole parsera, nie slot
        Assert.DoesNotContain("N01", rows[0].Keys);
        Assert.Equal(10574.11m + 1m, rows.Where(r => (string)r["FileName"]! == "ACTUALS_PAF_01.csv").Sum(r => (decimal)r["ValueObjCrcy"]!));

        var before = Latest("ACTUALS", asOf: afterFirst);                                          // stan po pierwszym imporcie
        Assert.Equal(6, before.Count);
        Assert.All(before, r => Assert.Equal(first.BatchId, (long)r["BatchId"]!));

        Assert.Empty(Latest("ACTUALS", sourceCode: "ACTUALS_CES"));
        Assert.Equal(15, Latest("ACTUALS", sourceCode: "ACTUALS_PAF").Count);
    }

    [SqlFact]
    public void Unknown_parser_is_an_error()
    {
        Use();

        var error = Assert.Throws<SqlException>(() => Latest("NIEZNANY"));

        Assert.Equal(50011, error.Number);
        Assert.Contains("NIEZNANY", error.Message);
    }

    [SqlFact]
    public void Project_filter_returns_only_project_definitions_of_its_objectives()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var tree = new PoTree();
        var root = tree.Add(new PoNode { Key = tree.NewKey(), WbsElement = "4D03GZ", Name = "projekt", ProjectDefinition = "4D03GZ" });
        tree.AddElement(root.Key, "4D03GZ000001", "element", null);
        Assert.True(new SqlProjectStore(_database!.Sql, _services.Clock, _services.User).Create("M28", "M28", ProjectTypes.Internal, tree).Success);

        var rows = Latest("ACTUALS", project: "M28");

        var row = Assert.Single(rows);   // migracja 063: tylko elementy struktury – 4D03GZ000041 (spoza nakładki) nie należy do programu
        Assert.Equal(("4D03GZ", "4D03GZ000001"), (row["ProjectDefinition"], row["WbsElement"]));
        Assert.Equal(6, Latest("ACTUALS").Count);
        Assert.Equal(50013, Assert.Throws<SqlException>(() => Latest("ACTUALS", project: "BRAK")).Number);
    }

    /// <summary>Raport kosztów projektu (migracja 013): Project definition nakładki × Cost Element, wykluczenia, słownik, okres i lata.</summary>
    [SqlFact]
    public void Project_cost_report_groups_by_project_definition_and_cost_element()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var tree = new PoTree();
        var group = tree.AddVirtual(null, "SWBS 2DI473");
        var project = tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = group.Key, WbsElement = "2DI473", Name = "Projekt 2DI473", ProjectDefinition = "2DI473" });
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = project.Key, WbsElement = "2DI473001001", Name = "element", ProjectDefinition = "2DI473" });
        Assert.True(new SqlProjectStore(_database!.Sql, _services.Clock, _services.User).Create("M28", "M28", ProjectTypes.Internal, tree).Success);
        using var connection = _database.Sql.Open();
        connection.Execute($"INSERT INTO {_database.Sql.Table("dict.Exclusion")} (RowId, Version, Project, WbsElement, Description, RecordedAt, RecordedBy) " +
                           "VALUES (1, 1, 'M28', '2DI473001002', N'poza raportem', SYSDATETIMEOFFSET(), 'test')");

        var rows = connection.Query(_database.Sql.Table("rep.ProjectCosts"), new { Project = "M28" }, commandType: CommandType.StoredProcedure)
            .Select(r => (IDictionary<string, object?>)r).ToList();

        Assert.Equal(["Grouping", "Project definition", "Project definition description", "Cost Element", "Cost Elem. Descr.", "Cost grouping", "Period 03/2026", "2026"],
            rows[0].Keys);
        Assert.Equal(2, rows.Count);   // 4D03GZ spoza nakładki; wiersze WBS 2DI473001002 wykluczone
        Assert.Equal(("SWBS 2DI473", "2DI473", "Projekt 2DI473", "0051105550", "PZL Mat Consump", "Direct Materials", 1254.51m, 1254.51m),
            ((string)rows[0]["Grouping"]!, (string)rows[0]["Project definition"]!, (string)rows[0]["Project definition description"]!, (string)rows[0]["Cost Element"]!,
             (string)rows[0]["Cost Elem. Descr."]!, (string)rows[0]["Cost grouping"]!, (decimal)rows[0]["Period 03/2026"]!, (decimal)rows[0]["2026"]!));
        Assert.Equal(("0092212550", 4800m), ((string)rows[1]["Cost Element"]!, (decimal)rows[1]["2026"]!));

        var (columns, report) = new SqlProjectStore(_database.Sql, _services.Clock, _services.User).CostReport("M28", "ValueObjCrcy");   // eksport z aplikacji
        Assert.Equal(rows[0].Keys, columns);
        Assert.Equal(1254.51m, report[0][7]);

        var usd = connection.Query(_database.Sql.Table("rep.ProjectCosts"), new { Project = "M28", Value = "ValueRepCur" }, commandType: CommandType.StoredProcedure)
            .Select(r => (IDictionary<string, object?>)r).ToList();
        Assert.NotEqual(1254.51m, (decimal)usd[0]["2026"]!);
        Assert.Equal(50014, Assert.Throws<SqlException>(() =>
            connection.Query(_database.Sql.Table("rep.ProjectCosts"), new { Project = "M28", Value = "Brak" }, commandType: CommandType.StoredProcedure).ToList()).Number);
    }

    /// <summary>
    /// Migracja 044: Grouping z drzewa Performance Objectives po elemencie WBS wiersza – elementy jednego Project definition
    /// pogrupowane przez finansistę pod różnymi węzłami najwyższego poziomu dają osobne wiersze, w kolejności drzewa.
    /// </summary>
    [SqlFact]
    public void Project_cost_report_takes_grouping_from_tree_node_of_each_wbs_element()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var tree = new PoTree();
        var design = tree.AddVirtual(null, "Konstrukcja");
        var production = tree.AddVirtual(null, "Produkcja");
        var project = tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = design.Key, WbsElement = "2DI473", Name = "Projekt 2DI473", ProjectDefinition = "2DI473" });
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = project.Key, WbsElement = "2DI473001002", Name = "inżynieria", ProjectDefinition = "2DI473" });
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = production.Key, WbsElement = "2DI473001001", Name = "wykonanie", ProjectDefinition = "2DI473" });
        var store = new SqlProjectStore(_database!.Sql, _services.Clock, _services.User);
        Assert.True(store.Create("M28", "M28", ProjectTypes.Internal, tree).Success);

        var (columns, rows) = store.CostReport("M28", "ValueObjCrcy");

        var total = columns.ToList().IndexOf("2026");
        Assert.Equal(
            [("Konstrukcja", "2DI473", "Projekt 2DI473", "0057120550", 430m), ("Konstrukcja", "2DI473", "Projekt 2DI473", "0094410550", 2400m),
             ("Produkcja", "2DI473", "Projekt 2DI473", "0051105550", 1254.51m), ("Produkcja", "2DI473", "Projekt 2DI473", "0092212550", 4800m)],
            rows.Select(r => ((string)r[0]!, (string)r[1]!, (string)r[2]!, (string)r[3]!, (decimal)r[total]!)));
    }

    /// <summary>Migracja 014: element CES dodany ręcznie (bez Project definition) – Project definition z jego WBS elementu.</summary>
    [SqlFact]
    public void Manually_added_top_element_without_project_definition_still_selects_its_costs()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var tree = new PoTree();
        tree.AddElement(null, "4D03GZ000001", "element dodany ręcznie", null);
        Assert.True(new SqlProjectStore(_database!.Sql, _services.Clock, _services.User).Create("M29", "M29", ProjectTypes.Internal, tree).Success);

        Assert.Single(Latest("ACTUALS", project: "M29"));
        var (columns, rows) = new SqlProjectStore(_database.Sql, _services.Clock, _services.User).CostReport("M29", "ValueObjCrcy");
        Assert.Equal(["0051105550"], rows.Select(r => (string)r[3]!));
        Assert.All(rows, r => Assert.Equal(("element dodany ręcznie", "4D03GZ", (string?)null), ((string)r[0]!, (string)r[1]!, (string?)r[2])));   // brak węzła 4D03GZ – bez opisu
        Assert.Equal(-230.40m, rows[0][columns.ToList().IndexOf("2026")]);
    }

    /// <summary>Migracja 016: ACWP po elemencie CES – suma całego ostatniego importu, bez wykluczeń, tylko elementy projektu.</summary>
    [SqlFact]
    public void Project_costs_by_ces_element_sum_whole_latest_import_without_exclusions()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var tree = new PoTree();
        var project = tree.Add(new PoNode { Key = tree.NewKey(), WbsElement = "2DI473", Name = "Projekt 2DI473", ProjectDefinition = "2DI473" });
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = project.Key, WbsElement = "2DI473001001", Name = "element", ProjectDefinition = "2DI473" });
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = project.Key, WbsElement = "2DI473001002", Name = "element 2", ProjectDefinition = "2DI473" });
        var store = new SqlProjectStore(_database!.Sql, _services.Clock, _services.User);
        Assert.True(store.Create("M28", "M28", ProjectTypes.Internal, tree).Success);
        using var connection = _database.Sql.Open();
        connection.Execute($"INSERT INTO {_database.Sql.Table("dict.Exclusion")} (RowId, Version, Project, CostElement, Description, RecordedAt, RecordedBy) " +
                           "VALUES (1, 1, 'M28', '0057120550', N'delegacje poza analizą', SYSDATETIMEOFFSET(), 'test')");

        var costs = store.CostsByElement("M28", "ValueObjCrcy");

        // 2DI473001001: 1 254,51 + 4 800; 2DI473001002: 2 400 bez wykluczonej delegacji (430); 4D03GZ – inny projekt.
        Assert.Equal(2, costs.Count);
        Assert.Equal(6054.51m, costs["2DI473001001"]);
        Assert.Equal(2400m, costs["2di473001002"]);
        Assert.Equal(50014, Assert.Throws<SqlException>(() => store.CostsByElement("M28", "Brak")).Number);

        // Migracja 036 – Actual DLH struktury: kwota i godziny (Total Quantity) jednym wywołaniem, te same wiersze co ACWP.
        var (amounts, hours, labor, material, _) = store.CostsAndHoursByElement("M28", "ValueObjCrcy", ProjectService.ActualsHours);
        Assert.Equal(costs, amounts);
        // Migracje 038–039 – ACWP według rodzaju kosztu (Cost Category: „Manufacturing and QA labor” – Hours, 0051105550 PZL Mat Consump – Materials).
        Assert.Equal((4800m, 1254.51m), (labor["2DI473001001"], material["2DI473001001"]));
        Assert.Equal(2400m, labor["2di473001002"]);   // 94410550 Engineering labor
        var kinds = connection.Query<(string CostElement, string? CostKind)>(
                $"SELECT CostElement, CostKind FROM {_database.Sql.Table("dict.CostCategory")} WHERE Project IS NULL AND SupersededAt IS NULL")
            .ToDictionary(k => k.CostElement, k => k.CostKind);
        Assert.Equal(("Materials", "Materials", "Materials", "Hours"),
            (kinds["0051105550"], kinds["0051102550"], kinds["0051103550"], kinds["0092212550"]));   // konta materiałowe – migracja 039
        Assert.Equal((32m, 12m), (hours["2DI473001001"], hours["2DI473001002"]));
        Assert.Empty(store.CostsAndHoursByElement("M28", "ValueObjCrcy", "Brak").Hours);   // brak pola godzin – bez godzin
        // Migracja 064 – rodzaj Materials Overhead (narzut materiałowy): osobno od Materials.
        connection.Execute($"UPDATE {_database.Sql.Table("dict.CostCategory")} SET CostKind = N'Materials Overhead' " +
                           "WHERE Project IS NULL AND SupersededAt IS NULL AND CostElement = '0051105550'");
        var overhead = store.CostsAndHoursByElement("M28", "ValueObjCrcy", ProjectService.ActualsHours);
        Assert.Equal((1254.51m, false), (overhead.MaterialOverhead!["2DI473001001"], overhead.Material.ContainsKey("2DI473001001")));
        connection.Execute($"UPDATE {_database.Sql.Table("dict.CostCategory")} SET CostKind = N'Materials' " +
                           "WHERE Project IS NULL AND SupersededAt IS NULL AND CostElement = '0051105550'");

        // Migracja 017: cost element rozliczeniowy (Cost Category „Rozliczeniowy”) – rozliczenie wychodzące (klasa partnera
        // inna niż „Profit analysis”) pominięte; zmiana projektu w Cost Category ma pierwszeństwo przed globalnym.
        Assert.Equal(1, connection.Execute($"UPDATE {_database.Sql.Table("dict.CostCategory")} SET IsSettlement = 1 " +
                                           "WHERE Project IS NULL AND SupersededAt IS NULL AND CostElement = '0092212550'"));   // pozycja z danych startowych
        Assert.Equal(1254.51m, store.CostsByElement("M28", "ValueObjCrcy")["2DI473001001"]);   // bez 4 800 (W30, klasa KSTL)
        // Migracja 043: także klasa partnera „Profit analysis” (rozliczenie do segmentu rentowności) – pominięte; raport
        // kosztów CES bez cost elementów rozliczeniowych.
        Assert.True(connection.Execute($"UPDATE {_database.Sql.Table("can.ActualsBalance")} SET PartnerObjectClass = N'Profit analysis' " +
                                       "WHERE CostElement = '0092212550'") > 0);
        Assert.Equal(1254.51m, store.CostsByElement("M28", "ValueObjCrcy")["2DI473001001"]);
        var report = store.CostReport("M28", "ValueObjCrcy");
        var costElement = report.Columns.ToList().IndexOf("Cost Element");
        Assert.DoesNotContain(report.Rows, r => (string?)r[costElement] == "0092212550");
        Assert.Contains(report.Rows, r => (string?)r[costElement] == "0051105550");
        connection.Execute($"INSERT INTO {_database.Sql.Table("dict.CostCategory")} (RowId, Version, Project, CostElement, IsSettlement, RecordedAt, RecordedBy) " +
                           "VALUES (900001, 1, 'M28', '0092212550', 0, SYSDATETIMEOFFSET(), 'test')");
        Assert.Equal(6054.51m, store.CostsByElement("M28", "ValueObjCrcy")["2DI473001001"]);   // w projekcie nie jest rozliczeniowy
    }

    /// <summary>
    /// Migracja 037: zestawienie ACTUALS po Project definition liczone przy imporcie – sumy jak w wierszach pliku; dwa projekty
    /// z jednego pliku (bez przypisanych źródeł) mają każdy swoje koszty; nowa wersja pliku zastępuje poprzednią w odczytach.
    /// </summary>
    [SqlFact]
    public void Actuals_balance_is_built_at_import_and_serves_every_project_of_a_shared_file()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var store = new SqlProjectStore(_database!.Sql, _services.Clock, _services.User);
        PoTree Tree(string definition, params string[] elements)
        {
            var tree = new PoTree();
            var root = tree.Add(new PoNode { Key = tree.NewKey(), WbsElement = definition, Name = definition, ProjectDefinition = definition });
            foreach (var element in elements)
                tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = root.Key, WbsElement = element, Name = "element", ProjectDefinition = definition });
            return tree;
        }
        Assert.True(store.Create("M28", "M28", ProjectTypes.Internal, Tree("2DI473", "2DI473001001")).Success);
        Assert.True(store.Create("GZ", "GZ", ProjectTypes.Internal, Tree("4D03GZ", "4D03GZ000001", "4D03GZ000041")).Success);

        using var connection = _database.Sql.Open();
        var balance = connection.QuerySingle<(int Rows, decimal Amount, decimal Hours)>(
            $"SELECT SUM(Rows), SUM(ValueObjCrcy), SUM(TotalQuantity) FROM {_database.Sql.Table("can.ActualsBalance")}");
        Assert.Equal((6, 10574.11m, 60m), balance);   // wszystkie wiersze pliku: 1 254,51 + 4 800 + 2 400 + 430 − 230,40 + 1 920; godziny 32 + 12 + 16

        // Waluta projektu z kolumny waluty zestawu walutowego: Object Currency – PLN, Report currency – USD.
        Assert.Equal(["PLN"], store.ProjectCurrencies("M28", "ObjectCurrency"));
        Assert.Equal(["USD"], store.ProjectCurrencies("M28", "ReportCurrency"));
        // Kreator (projekt niezapisany): waluta z kodów nakładki; kod spoza danych – brak waluty.
        Assert.Equal(["USD"], store.CurrenciesOf(["2DI473", "2DI473001001"], "ReportCurrency"));
        Assert.Empty(store.CurrenciesOf(["XYZ"], "ObjectCurrency"));
        Assert.Empty(store.CurrenciesOf([], "ObjectCurrency"));

        var (m28, m28Hours, _, _, _) = store.CostsAndHoursByElement("M28", "ValueObjCrcy", ProjectService.ActualsHours);
        Assert.Equal((6054.51m, 32m), (m28["2DI473001001"], m28Hours["2DI473001001"]));
        var (gz, gzHours, _, _, _) = store.CostsAndHoursByElement("GZ", "ValueObjCrcy", ProjectService.ActualsHours);
        Assert.Equal((-230.40m, 1920m, 16m), (gz["4D03GZ000001"], gz["4D03GZ000041"], gzHours["4D03GZ000041"]));
        Assert.DoesNotContain("2DI473001001", gz.Keys);

        // Nowa wersja tego samego pliku – odczyty biorą tylko ją (zestawienie starej wersji zostaje, ale nie jest czytane).
        Write("ACTUALS_PAF_01.csv", 1, new DateTime(2026, 10, 13, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        Assert.Equal(2, connection.ExecuteScalar<int>($"SELECT COUNT(DISTINCT FileId) FROM {_database.Sql.Table("can.ActualsBalance")}"));
        var latest = store.CostsAndHoursByElement("M28", "ValueObjCrcy", ProjectService.ActualsHours).Amounts;
        Assert.Equal((m28.Count, 6054.51m), (latest.Count, latest["2DI473001001"]));   // bez podwójnego liczenia
        Assert.DoesNotContain("2DI473001003", latest.Keys);   // migracja 063: element dopisany w nowej wersji spoza struktury – tylko propozycja

        // Nowe elementy PSP do decyzji w edycji struktury: ten sam Project definition co elementy programu, spoza struktur
        // programów; elementy 4D03GZ należą do struktury GZ – nie są propozycją ani dla GZ, ani dla M28 (inny Project definition).
        var news = store.NewElements("M28", "ValueObjCrcy");
        Assert.Equal([("2DI473001002", "2DI473", 2830m, 12m), ("2DI473001003", "2DI473", 1m, 0m)],
            news.Rows.OrderBy(r => r.WbsElement).Select(r => (r.WbsElement, r.ProjectDefinition, r.Amount, r.Hours)));
        // Nazwa – CO object name wierszy elementu: najczęstsza, remis – późniejszy wiersz pliku; 2DI473001003 – „x”.
        Assert.Equal(["PAF2 - delegacja", "x"], news.Rows.OrderBy(r => r.WbsElement).Select(r => r.Name));
        Assert.Empty(store.NewElements("GZ", "ValueObjCrcy").Rows);
        // Element tylko z kontem rozliczeniowym (jak 4D075D.01 – Sales Billed) – nadal propozycja, kwota bez konta rozliczeniowego (0).
        using (var settlement = _database!.Sql.Open())
            Assert.Equal(1, settlement.Execute($"UPDATE {_database.Sql.Table("dict.CostCategory")} SET IsSettlement = 1 " +
                                               "WHERE Project IS NULL AND SupersededAt IS NULL AND CostElement = '0051105550'"));
        Assert.Contains(store.NewElements("M28", "ValueObjCrcy").Rows, r => (r.WbsElement, r.Amount) == ("2DI473001003", 0m));
    }

    /// <summary>
    /// Migracja 063 (przypadek ZEUS): program złożony z dwóch projektów CES pod węzłami wirtualnymi, elementy PSP bez kropek –
    /// Project definition węzła (wyprowadzony z kodu elementu) nie ma znaczenia; koszty z elementów struktury, pozostałe
    /// elementy tych Project definition – propozycje.
    /// </summary>
    [SqlFact]
    public void Program_of_two_ces_projects_under_virtual_nodes_gets_costs_of_its_elements()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();
        var tree = new PoTree();
        var a = tree.AddVirtual(null, "Część A");
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = a.Key, WbsElement = "2DI473001001", Name = "A", ProjectDefinition = "2DI473001001" });
        var b = tree.AddVirtual(null, "Część B");
        tree.Add(new PoNode { Key = tree.NewKey(), ParentKey = b.Key, WbsElement = "4D03GZ000001", Name = "B", ProjectDefinition = "4D03GZ000001" });
        var store = new SqlProjectStore(_database!.Sql, _services.Clock, _services.User);
        Assert.True(store.Create("ZEUS", "ZEUS", ProjectTypes.Internal, tree).Success);

        var costs = store.CostsByElement("ZEUS", "ValueObjCrcy");
        Assert.Equal((6054.51m, -230.40m, 2), (costs["2DI473001001"], costs["4D03GZ000001"], costs.Count));
        Assert.Equal(3, Latest("ACTUALS", project: "ZEUS").Count);
        Assert.Equal(["2DI473", "4D03GZ"], store.CostReport("ZEUS", "ValueObjCrcy").Rows.Select(r => (string)r[1]!).Distinct().Order());
        var zeus = store.NewElements("ZEUS", "ValueObjCrcy").Rows.OrderBy(r => r.WbsElement).ToList();
        Assert.Equal([("2DI473001002", "PAF2 - delegacja"), ("4D03GZ000041", "CAB - koszty pośrednie")], zeus.Select(r => (r.WbsElement, r.Name)));
    }

    /// <summary>Migracja 018: cost elementy całego ostatniego importu ACTUALS i „Uzupełnij z ACTUALS” w Cost Category (same nowe pozycje).</summary>
    [SqlFact]
    public void Missing_cost_elements_from_actuals_are_added_to_cost_category()
    {
        Use();
        Write("ACTUALS_PAF_01.csv", 0, new DateTime(2026, 10, 6, 23, 0, 0, DateTimeKind.Utc));
        _import.Run();

        var elements = new PzlEv.Shared.Utils.Data.Sql.SqlCostElementSource(_database!.Sql).CostElements();
        Assert.Equal(5, elements.Count);   // 6 wierszy wzorca, 51105550 dwa razy
        Assert.Contains(elements, e => e.CostElement.EndsWith("9221X550") && e.Name == "PZL MFG Indirect" && e.Rows == 1);

        var store = new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql, _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables);
        var dictionaries = new PzlEv.Shared.Utils.Dictionaries.DictionaryService(store, _app.Journal);
        var spec = PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Get(PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.CostCategory);
        using (var connection = _database.Sql.Open())   // w danych startowych są wszystkie cost elementy wzorca – jeden usunięty
            Assert.Equal(1, connection.Execute($"UPDATE {_database.Sql.Table("dict.CostCategory")} SET SupersededAt = SYSDATETIMEOFFSET(), SupersededBy = 'test' " +
                                               "WHERE Project IS NULL AND SupersededAt IS NULL AND CostElement = '9221X550'"));
        var before = dictionaries.Load(spec);
        var (rows, added) = PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.CostCategoryWithActuals(before, elements);
        var preview = dictionaries.PreviewRows(spec, rows, "ACTUALS");

        Assert.Equal(1, added);
        Assert.Equal(added, preview.Added.Count);
        Assert.Empty(preview.Removed);
        Assert.Empty(preview.Changed);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved, dictionaries.ApplyImport(spec, preview).Status);
        var after = dictionaries.Load(spec);
        Assert.Equal(before.Count + added, after.Count);
        Assert.Contains(after, r => r["Numer elementu kosztowego"] == "9221X550" && r["Opis"] == "PZL MFG Indirect" && r["Cost Category"] is null);

        // Drugie uzupełnienie – nic nowego.
        Assert.Equal(0, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.CostCategoryWithActuals(after, elements).Added);
    }
}
