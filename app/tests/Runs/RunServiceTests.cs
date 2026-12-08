using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Administration.Models;
using PzlEv.Modules.Administration.Services;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Services;
using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Runs;

/// <summary>Przebieg projektu na bazie: tydzień z kalendarza, przypięcie danych ACTUALS, kontrole, porównanie z poprzednim przebiegiem.</summary>
public sealed class RunServiceTests : IDisposable
{
    private const string NetZero = "Netowanie do 0 w okresach zamkniętych";

    private readonly TestServices _services = new();
    private readonly string _root = Directory.CreateTempSubdirectory("pzl-ev-runs-").FullName;
    private TestDatabase? _database;

    [SqlFact]
    public void Run_pins_project_data_checks_it_and_compares_with_previous_week()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var config = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User), app.Journal);
        var rabit = Assert.Single(config.Locations());
        Assert.True(config.SaveLocation(new LocationInput(rabit.LocationId, rabit.Version, rabit.Name, rabit.Path, Active: false)).Success);
        var import = new ImportService(new SqlImportStore(_database.Sql), app);
        Directory.CreateDirectory(app.Config.ImportFolder);
        var file = Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_01.csv");
        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), file);
        Assert.Equal(FileDecisions.Imported, Assert.Single(import.Run().Files).Decision);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);   // Project definition danych testowych
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var store = new SqlRunStore(_database.Sql);
        var service = new RunService(store, app, imports: () => new TestSourceImport(import));

        // Weryfikacja programu: bez źródeł danych i zestawu walutowego – przebieg odrzucony (bez akceptacji błędów).
        var rejected = service.Execute("PAF");
        var refused = Assert.Single(store.Pins("PAF", 10));
        Assert.Equal(RunStepStatuses.Failed, store.Steps(refused.PinId)[0].Status);
        Assert.Contains(store.Issues(refused.PinId), i => i.CheckName == RunService.Verified && i.Level == CheckLevel.Error && i.Element == "Źródła danych");
        Assert.Contains(store.Issues(refused.PinId), i => i.CheckName == RunService.Verified && i.Level == CheckLevel.Error && i.Element == "Waluta ACTUALS");
        Assert.StartsWith("Błędów etapu „Weryfikacja programu” nie można zaakceptować", service.Confirm(refused.PinId, 1, "i tak dalej").Summary);
        Assert.Equal(RunStatuses.Blocked, rejected.Status);
        TestSourceImport.ProgramReady(_database.Sql, "PAF");
        _services.Clock.Advance(TimeSpan.FromMinutes(1));

        var first = service.Execute("PAF");

        Assert.Equal("R-PAF-2026-10-T40", first.Code);   // 2026-10-02 – tydzień 40, okres 2026-10
        var pin = store.Pins("PAF", 10)[0];
        Assert.Equal(2, pin.PinNo);
        Assert.Equal((4L, first.Status), (pin.Rows, pin.Status));   // 4 z 6 wierszy pliku – Project definition 2DI473
        Assert.Equal(4, store.Balance(pin.PinId).Sum(r => r.Rows));
        // Definicja wbudowana: weryfikacja, import, przypięcie – zakończone; walidacja ACTUALS – błąd netowania zatrzymuje przebieg, dalsze etapy czekają.
        Assert.Equal([RunStepStatuses.Done, RunStepStatuses.Done, RunStepStatuses.Done, RunStepStatuses.Failed, RunStepStatuses.Waiting, RunStepStatuses.Waiting],
            store.Steps(pin.PinId).Select(s => s.Status));
        Assert.Equal(RunStatuses.Blocked, pin.Status);
        Assert.Equal("Potwierdzenie wymaga komentarza.", service.Confirm(pin.PinId, 4, " ").Summary);
        Assert.Equal(RunStepStatuses.Failed, store.Steps(pin.PinId)[3].Status);   // ponowne wykonanie bez poprawy danych – nadal błąd
        Assert.Equal(RunStatuses.Blocked, service.Rerun(pin.PinId, 4).Status);
        var issues = store.Issues(pin.PinId);
        Assert.Contains(issues, i => i.CheckName == RunService.Verified && i.Level == CheckLevel.Warning && i.Element == "Lokalizacje RABIT");   // pliki z folderu ręcznego
        Assert.Contains(issues, i => i.CheckName == RunService.Verified && i.Level == CheckLevel.Pass && i.Message.StartsWith("Zestaw walutowy ACTUALS: Object Currency"));
        Assert.Contains(issues, i => i.CheckName == "Import" && i.Level == CheckLevel.Pass);
        Assert.Contains(issues, i => i.CheckName == NetZero && i.Level == CheckLevel.Error && i.Element == "2DI473001001");   // dane bez rozliczenia
        Assert.Equal(CheckLevel.Pass, Assert.Single(issues, i => i.CheckName == "Cost element spoza słownika Cost Category").Level);   // cost elementy projektu są w słowniku
        Assert.Equal(RunRules.ActualsStarters.Count, issues.Where(i => i.StepNo == 4).Select(i => i.CheckName).Distinct().Count());   // każda reguła etapu – wynik
        Assert.True(store.HasEv(pin.PinId));
        Assert.Contains(issues, i => i.CheckName == RunService.Pinned && i.Message.StartsWith("Dane ACTUALS: 1 plik(ów)") && i.Message.EndsWith("pierwszy przebieg programu"));
        Assert.Contains(issues, i => i.CheckName == RunService.Pinned && i.Details is not null && i.Message.StartsWith("ACTUALS_PAF_01.csv"));   // plik – wiersz wyniku
        Assert.Equal(pin.PinId, store.Latest()["PAF"].PinId);

        // Test reguły na programie (bez zapisu wyników): wiersze zapytania, opis wyniku; błąd SQL z linią zapytania reguły.
        var templates = new RunTemplateService(new PzlEv.Shared.Utils.Dictionaries.DictionaryService(new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql,
            _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables), app.Journal), store);
        var test = templates.TestRule(RunRules.Starter(NetZero)!, "PAF");
        Assert.Null(test.Result.Error);
        Assert.Contains(test.Descriptions, d => d.StartsWith("2DI473001001: saldo"));
        Assert.StartsWith("Uruchomienie R-PAF-2026-10-T40 #2", test.Note);   // #1 – odrzucony w etapie Weryfikacja programu
        Assert.StartsWith("linia 3: ", templates.TestRule(new RunRule("x", CheckLevel.Error, true, "SELECT ElementWBS\nFROM biezace\nWHERE Brak = 1"), "PAF").Result.Error);
        Assert.Equal(["Brak"], templates.TestRule(new RunRule("x", CheckLevel.Error, true, "SELECT ElementWBS FROM biezace", "{Brak} {elementwbs}"), "PAF").UnknownColumns);

        // Linie ACTUALS wiersza wyniku: zakres z kolumn wiersza (netowanie – element WBS), stan plików z przypięcia.
        var net = issues.First(i => i.CheckName == NetZero && i.Element == "2DI473001001");
        var (scope, description) = RunOverview.ActualsScope(net, _ => [])!.Value;
        Assert.Equal("ElementWBS = 2DI473001001", description);
        var asOf = store.Steps(pin.PinId)[2].FinishedAt!.Value;
        var lines = store.ActualsLines(scope, asOf, "ValueObjCrcy", 500);
        var balance = store.Balance(pin.PinId).Where(r => r.WbsElement == "2DI473001001").ToList();
        Assert.Equal((balance.Sum(r => r.Rows), balance.Sum(r => r.Amount)), (lines.Count, lines.Sum));
        Assert.All(lines.Rows, l => Assert.Equal("2DI473001001", l.WbsElement));
        var program = store.ActualsLines(new RunActualsScope(pin.PinId, null, null, null, null), asOf, "ValueObjCrcy", 1);
        Assert.Equal((4, 1), (program.Count, program.Rows.Count));   // elementy WBS programu (4 z 6 wierszy pliku), pierwsza linia wg |kwoty|
        var byElement = store.ActualsLines(new RunActualsScope(pin.PinId, null, [lines.Rows[0].CostElement!], lines.Rows[0].FiscalYear, lines.Rows[0].Period),
            asOf, "ValueObjCrcy", 500);
        Assert.Contains(byElement.Rows, l => l.RowNumber == lines.Rows[0].RowNumber);

        // Akceptacja błędu przez analityka (komentarz): etap zakończony z błędami w wynikach, komentarz w etapie, dalsze etapy wykonane.
        service.Confirm(pin.PinId, 4, "znany błąd netowania");
        var accepted = store.Steps(pin.PinId);
        Assert.Equal(RunStepStatuses.Done, accepted[3].Status);
        Assert.True(accepted[3].Errors > 0);
        Assert.EndsWith("błędy zaakceptowane (" + accepted[3].Errors + "): znany błąd netowania", accepted[3].Comment);
        Assert.NotEqual(RunStepStatuses.Waiting, accepted[4].Status);

        // Tydzień później: nowa wersja pliku z dodatkowym wierszem – porównanie z przebiegiem tygodnia 40.
        _services.Clock.Advance(TimeSpan.FromDays(7));
        File.AppendAllText(file, "2DI473;2DI473001003;51105550;x;x;PLN;10,00;PLN;10,00;USD;2,50;0,000;;;;;;;;2026;2026-03-31;3;\r\n");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(FileDecisions.Imported, Assert.Single(import.Run().Files).Decision);

        var second = service.Execute("PAF");

        Assert.Equal("R-PAF-2026-10-T41", second.Code);
        var next = store.Pins("PAF", 10)[0];
        Assert.Equal(5L, next.Rows);
        var compared = store.Issues(next.PinId);
        Assert.Contains(compared, i => i.Message.StartsWith("Porównanie z przebiegiem R-PAF-2026-10-T40 #2"));
        Assert.Contains(compared, i => i.Message.EndsWith("nowe względem przebiegu R-PAF-2026-10-T40 #2: ACTUALS_PAF_01.csv"));   // nowa wersja pliku
        Assert.Equal(CheckLevel.Pass, Assert.Single(compared, i => i.CheckName == "Mniej wierszy niż w poprzednim przebiegu").Level);
        Assert.Contains(compared, i => i.CheckName == "Największe odchylenia raport do raportu" && i.Element == "2DI473001003"
            && RunRules.ReadDetails(i.Details).Single(d => d.Column == "Zmiana").Number == 10m);
        Assert.Contains(compared, i => i.CheckName == "Zmiana salda okresu zamkniętego" && i.Element == "2DI473001003");   // 2026/03 zmieniony po zamknięciu

        // Przebieg projektu u innej osoby – drugi nie startuje.
        var other = _services.App(_root, _database.Sql);
        using (other.Locks.TryAcquire(RunService.ProjectLock("PAF"), out _))
            Assert.StartsWith("Przebieg programu PAF trwa", service.Execute("PAF").Summary);

        // Zatwierdzenie ACTUALS: struktura na danych zatwierdzonego przebiegu – stan z przypięcia; import po zatwierdzeniu nie zmienia
        // kosztów struktury do kolejnego zatwierdzenia. Szablon bez klocka „Zatwierdzenie ACTUALS” – zakończona walidacja ACTUALS
        // (T40 #1 – błędy zaakceptowane; T41 #1 – zatrzymany na błędzie, niezatwierdzony).
        var projects = new SqlProjectStore(_database.Sql, _services.Clock, _services.User);
        Assert.Equal((pin.Code, pin.PinNo), (projects.ApprovedActuals("PAF")!.RunCode, projects.ApprovedActuals("PAF")!.PinNo));
        // Szablon typu programu – domyślny przed „Wewnętrzny” (Wszystkie; jeden aktywny szablon domyślny na typ – słownik „Definicje przebiegów”).
        var approval = new RunDefinition("A – zatwierdzenie ACTUALS", ProjectTypes.Internal, [.. RunDefinitions.StandardSteps.Take(4), RunDefinitions.ActualsApproval(5)]);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved, templates.Save(approval, isActive: true).Status);
        service.Execute("PAF");
        var approving = store.Pins("PAF", 1)[0];
        Assert.Contains(store.Issues(approving.PinId), i => i.Message.EndsWith("bez zmian względem przebiegu R-PAF-2026-10-T41 #1 (te same dane)"));
        service.Confirm(approving.PinId, 4, "znany błąd netowania");
        Assert.Equal(RunStepStatuses.NeedsAction, store.Steps(approving.PinId)[4].Status);   // czeka na zatwierdzenie danych
        Assert.Equal(pin.Code, projects.ApprovedActuals("PAF")!.RunCode);                     // z klockiem – liczy się tylko zatwierdzenie
        Assert.Equal(RunStatuses.Errors, service.Confirm(approving.PinId, 5, "dane ACTUALS sprawdzone").Status);
        var approved = projects.ApprovedActuals("PAF")!;
        Assert.Equal((approving.Code, approving.PinNo, store.Steps(approving.PinId)[2].FinishedAt), (approved.RunCode, approved.PinNo, (DateTimeOffset?)approved.AsOf));
        var atApproval = projects.CostsAndHoursByElement("PAF", "ValueObjCrcy", "TotalQuantity", approved.AsOf).Amounts;

        _services.Clock.Advance(TimeSpan.FromHours(1));
        File.AppendAllText(file, "2DI473;2DI473001003;51105550;x;x;PLN;10,00;PLN;10,00;USD;2,50;0,000;;;;;;;;2026;2026-03-31;3;\r\n");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(2));
        Assert.Equal(FileDecisions.Imported, Assert.Single(import.Run().Files).Decision);

        Assert.Equal(atApproval, projects.CostsAndHoursByElement("PAF", "ValueObjCrcy", "TotalQuantity", approved.AsOf).Amounts);   // stan zatwierdzony
        Assert.Equal(atApproval["2DI473001003"] + 10m, projects.CostsAndHoursByElement("PAF", "ValueObjCrcy", "TotalQuantity").Amounts["2DI473001003"]);   // ostatni import
        Assert.Equal(approved, projects.ApprovedActuals("PAF"));

        // Usunięcie programu – z przebiegami, etapami, danymi przypiętymi i wynikami.
        Assert.True(projects.Delete("PAF") > 0);
        Assert.Empty(store.Pins("PAF", 10));
        Assert.Empty(store.Issues(approving.PinId));
        Assert.Empty(store.Balance(approving.PinId));
        Assert.Null(projects.Find("PAF"));
    }

    /// <summary>
    /// Projekt CAS: przebieg liczy koszty po narzutach CAS (koszt brutto = ACWP struktury), kontrola netowania do 0 – na danych
    /// źródłowych (saldo okresów zamkniętych bez narzutów).
    /// </summary>
    [SqlFact]
    public void Cas_project_run_checks_costs_after_cas_burdens()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var config = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User), app.Journal);
        var rabit = Assert.Single(config.Locations());
        Assert.True(config.SaveLocation(new LocationInput(rabit.LocationId, rabit.Version, rabit.Name, rabit.Path, Active: false)).Success);
        Directory.CreateDirectory(app.Config.ImportFolder);
        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_01.csv"));
        Assert.Equal(FileDecisions.Imported, Assert.Single(new ImportService(new SqlImportStore(_database.Sql), app).Run().Files).Decision);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        var projects = new SqlProjectStore(_database.Sql, _services.Clock, _services.User);
        Assert.True(projects.Create("PAF", "PAF", ProjectTypes.Cas, tree).Success);
        var dictionaries = new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql, _services.Clock, _services.User,
            [.. PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables, .. PzlEv.Modules.Projects.Services.ProjectDictionaries.Tables]);
        var project = new PzlEv.Modules.Projects.Services.ProjectService(projects, dictionaries, app.Journal,
            new PzlEv.Modules.Projects.Services.ProjectFolders(Path.Combine(_root, "Projekty")), null);
        var store = new SqlRunStore(_database.Sql);
        var service = new RunService(store, app, ProgramReady(app), processes: () => new PzlEv.Modules.Projects.Services.ProjectProcessSource(project));

        var outcome = service.Execute("PAF");

        var pin = Assert.Single(store.Pins("PAF", 10));
        var acwp = project.CostsAndHoursByElement("PAF", "ValueObjCrcy").Amounts.Values.Sum();
        Assert.True(acwp > 8884.51m);                                                    // 1 254,51 + 4 800 + 2 400 + 430 z narzutami
        Assert.Equal(Math.Round(acwp, 2), Math.Round(pin.GrossCost!.Value, 2));
        Assert.Equal(8884.51m, pin.Balance);                                             // saldo okresów zamkniętych – dane źródłowe
        var issues = store.Issues(pin.PinId);
        Assert.Contains(issues, i => i.CheckName == "Koszty po narzutach CAS" && i.Level == CheckLevel.Pass && i.Message.Contains("w PLN"));
        Assert.Contains(issues, i => i.CheckName == NetZero && i.Level == CheckLevel.Error
            && i.Message.Replace('\u00a0', ' ').Contains("saldo programu 8 884,51"));   // Walidacja ACTUALS – dane źródłowe (przed narzutami)
        var ev = store.RunRule("SELECT SUM(Kwota) AS Koszt FROM ev", new RunRuleContext(pin.PinId, null, "PAF", (2026, 9), (2026, 10), "PLN", "CAS"));
        Assert.Equal(Math.Round(acwp, 2), Math.Round((decimal)ev.Rows.Single()[0]!, 2));   // tabela ev – koszty po narzutach CAS
        Assert.NotEqual(RunStatuses.Failed, outcome.Status);
    }

    /// <summary>
    /// Import w przebiegu – tylko kompletny zestaw plików: prefiks ACTUALS_PAF znajduje dwa pliki, pierwszy zapisany, w drugim błąd wartości –
    /// pierwszy wycofany (decyzja „wycofany”, plik nie w bazie), etap Import źródeł – błąd bez akceptacji (przebieg odrzucony); po poprawie
    /// drugiego pliku „Wykonaj ponownie” importuje oba pliki.
    /// </summary>
    [SqlFact]
    public void Run_import_withdraws_all_files_when_any_file_of_the_set_fails()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var imports = ProgramReady(app, withFile: false);
        var good = Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_01.csv");
        var bad = Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_02.csv");
        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), good);
        File.WriteAllText(bad, File.ReadAllText(good).Replace("1 254,51", "abc"));   // wartość niezgodna z typem – plik z błędem
        var store = new SqlRunStore(_database.Sql);
        var service = new RunService(store, app, imports);

        service.Execute("PAF");

        var pin = store.Pins("PAF", 1)[0];
        var import = store.Steps(pin.PinId)[1];
        Assert.Equal((RunActions.Import, RunStepStatuses.Failed), (import.Action, import.Status));
        Assert.Equal(RunStepStatuses.Waiting, store.Steps(pin.PinId)[2].Status);                       // bez przypięcia stanu
        Assert.Contains(store.Issues(pin.PinId), i => i.StepNo == 2 && i.Level == CheckLevel.Error && i.Message.StartsWith("Przebieg odrzucony – import")
                                                      && i.Message.Contains("wycofano wszystkie zapisane pliki (1)"));
        Assert.StartsWith("Błędów etapu „Import źródeł” nie można zaakceptować", service.Confirm(pin.PinId, 2, "tylko jeden plik").Summary);
        var importStore = new SqlImportStore(_database.Sql);
        var batch = importStore.Batches(1)[0];
        Assert.Equal("wycofany – zestaw niekompletny", batch.Status);
        var seen = importStore.Seen(batch.Id);
        Assert.Equal([("ACTUALS_PAF_01.csv", FileDecisions.Withdrawn), ("ACTUALS_PAF_02.csv", FileDecisions.Error)],
            seen.OrderBy(f => f.FileName).Select(f => (f.FileName, f.Decision)));
        Assert.Null(importStore.FindByHash(seen.Single(f => f.FileName == "ACTUALS_PAF_01.csv").Sha256!));   // zapisany plik wycofany z bazy

        // Poprawiony drugi plik – ponowne wykonanie importuje cały zestaw.
        File.WriteAllText(bad, File.ReadAllText(good).Replace("2DI473001001", "2DI473001009"));
        File.SetLastWriteTimeUtc(bad, DateTime.UtcNow.AddMinutes(1));
        service.Rerun(pin.PinId, 2);
        Assert.Equal(RunStepStatuses.Done, store.Steps(pin.PinId)[1].Status);
        var again = importStore.Seen(importStore.Batches(1)[0].Id);
        Assert.All(again, f => Assert.Equal(FileDecisions.Imported, f.Decision));
        Assert.Equal(2, again.Count);
    }

    /// <summary>
    /// Import RABIT (pełny, ekran Import) w toku – przebiegi zablokowane: nowe uruchomienie odrzucone, kontynuacja bez wykonania etapów.
    /// Źródło programu bez plików w lokalizacjach – import przebiegu niekompletny (błąd, przebieg odrzucony).
    /// </summary>
    [SqlFact]
    public void Runs_are_blocked_while_rabit_import_runs_and_source_without_files_rejects_the_run()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var imports = ProgramReady(app, withFile: false);
        var store = new SqlRunStore(_database.Sql);
        var service = new RunService(store, app, imports);

        var other = _services.App(_root, _database.Sql);
        using (other.Locks.TryAcquire(ImportService.LockName, out _))
        {
            var refused = service.Execute("PAF");
            Assert.True(refused.Failed);
            Assert.StartsWith("Przebieg zablokowany – trwa import RABIT", refused.Summary);
            Assert.Empty(store.Pins("PAF", 10));
        }

        service.Execute("PAF");   // bez plików ACTUALS_PAF w lokalizacjach
        var pin = store.Pins("PAF", 1)[0];
        Assert.Equal(RunStepStatuses.Failed, store.Steps(pin.PinId)[1].Status);
        Assert.Contains(store.Issues(pin.PinId), i => i.StepNo == 2 && i.Message.StartsWith("Źródło ACTUALS_PAF: brak plików w lokalizacjach"));

        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_01.csv"));
        using (other.Locks.TryAcquire(ImportService.LockName, out _))
            Assert.StartsWith("Przebieg zablokowany – trwa import RABIT", service.Rerun(pin.PinId, 2).Summary);
        Assert.Equal(RunStepStatuses.Ready, store.Steps(pin.PinId)[1].Status);   // ponowne wykonanie czeka na koniec importu
        service.Continue(pin.PinId);
        Assert.Equal(RunStepStatuses.Done, store.Steps(pin.PinId)[1].Status);
    }

    /// <summary>
    /// Program gotowy do przebiegu (etap Weryfikacja programu): źródło ACTUALS_PAF, zestaw walutowy ACTUALS; import z folderu ręcznego
    /// (lokalizacja RABIT testów – nieaktywna).
    /// </summary>
    private Func<ISourceImport?> ProgramReady(AppServices app, string project = "PAF", bool withFile = true)
    {
        var config = new SourceConfigService(new SqlSourceConfigStore(_database!.Sql, _services.Clock, _services.User), app.Journal);
        foreach (var rabit in config.Locations().Where(l => l.Active))
            Assert.True(config.SaveLocation(new LocationInput(rabit.LocationId, rabit.Version, rabit.Name, rabit.Path, Active: false)).Success);
        Directory.CreateDirectory(app.Config.ImportFolder);
        var file = Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_01.csv");
        if (withFile && !File.Exists(file))
            File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), file);   // przebieg wymaga plików każdego źródła programu
        TestSourceImport.ProgramReady(_database.Sql, project);
        var import = new ImportService(new SqlImportStore(_database.Sql), app);
        return () => new TestSourceImport(import);
    }

    /// <summary>Atrapa ICamReview: estymacje programu w cyklu zmieniane przez test (decyzje finansisty między wykonaniem a akceptacją etapu).</summary>
    private sealed class FakeCamReview : ICamReview
    {
        public List<CamReviewItem> Items { get; } = [];

        public string? AskedPeriod { get; private set; }

        public static CamReviewItem Item(string wp, string status, bool required = true) =>
            new("PAF", wp, "2026-10", $"Pakiet {wp}", "0412", required, status, 100, 0, "PLN", null, null, null, null, null, null, null, null);

        public List<(string Cycle, long? PinId, bool Resend)> Notified { get; } = [];

        public CamCycle Cycle(DateOnly day, bool weekly = false) => new("2026-10", new DateOnly(2026, 10, 30));

        public CamCycle CycleOf(string code) => new(AskedPeriod = code, new DateOnly(2026, 10, 30));

        public CamNotifyResult Notify(string project, CamCycle cycle, long? pinId, bool resend)
        {
            Notified.Add((cycle.Period, pinId, resend));
            // Jak CamService.Notify: powiadamiani tylko CAM-owie z zaległymi estymacjami (do zrobienia / szkic / zwrócona).
            if (Notified.Count > 1 && !Items.Any(i => i.Required && i.Status is CamStatuses.ToDo or CamStatuses.Draft or CamStatuses.Returned))
                return new CamNotifyResult([], []);
            return new CamNotifyResult(
                [new("0412", "Anna Nowak", "anna.nowak@pzl.pl", DateTimeOffset.Now, "t", "WP-3", CamNotificationResults.Sent, null),
                 new("0577", "Jan Lis", null, DateTimeOffset.Now, "t", "WP-4", CamNotificationResults.NoEmail, "brak adresu e-mail w słowniku Osoby")],
                ["0999"]);
        }

        public IReadOnlyList<CamNotification> Notifications(string project, string cycle) => [];

        public CamReview Program(string project, CamCycle cycle) => new(cycle, [.. Items]);

        public IReadOnlyList<CamReviewItem> Saved(string project, string period) => Items;

        public CamDecision Approve(CamReviewItem item) => new(true, "");

        public CamDecision Return(CamReviewItem item, string note) => new(true, "");

        public CamDecision Reopen(CamReviewItem item, string comment) => new(true, "");
    }

    /// <summary>
    /// Klocek „Estymacje CAM”: etap czeka na finansistę – podsumowanie wymaganych WP i WARNING dla WP bez zatwierdzonej estymacji (cykl – okres
    /// tygodnia przebiegu); akceptacja z komentarzem zapisuje stan z chwili akceptacji (także z brakami).
    /// </summary>
    [SqlFact]
    public void Cam_estimates_step_waits_for_finance_and_records_the_state_at_acceptance()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var store = new SqlRunStore(_database.Sql);
        var templates = new RunTemplateService(new PzlEv.Shared.Utils.Dictionaries.DictionaryService(new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql,
            _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables), app.Journal), store);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved,
            templates.Save(new RunDefinition("E – estymacje CAM", ProjectTypes.Internal, [.. RunDefinitions.FixedSteps, RunDefinitions.EtcApproval(4, RunConditions.Always, notify: false)]), isActive: true).Status);
        var cams = new FakeCamReview();
        cams.Items.AddRange([FakeCamReview.Item("WP-1", CamStatuses.Approved), FakeCamReview.Item("WP-2", CamStatuses.Sent), FakeCamReview.Item("WP-3", CamStatuses.ToDo),
            FakeCamReview.Item("WP-9", CamStatuses.Draft, required: false)]);
        var service = new RunService(store, app, ProgramReady(app), cams: () => cams);

        service.Execute("PAF");

        var pin = store.Pins("PAF", 1)[0];
        Assert.Equal("2026-T40", cams.AskedPeriod);                                                    // cykl tygodniowy (każdy przebieg) – tydzień przebiegu
        Assert.Empty(cams.Notified);                                                                    // bez powiadomienia CAM-ów
        var step = store.Steps(pin.PinId)[3];
        Assert.Equal((RunActions.ApproveEtc, RunStepStatuses.NeedsAction, 3), (step.Action, step.Status, step.Warnings));   // podsumowanie + 2 WP
        var issues = store.Issues(pin.PinId).Where(i => i.StepNo == 4).ToList();
        Assert.Contains(issues, i => i.Level == CheckLevel.Warning && i.Element is null && i.Message.StartsWith("Estymacje CAM 2026-T40: zatwierdzone 1 z 3 wymaganych"));
        Assert.Equal(["WP-2", "WP-3"], issues.Where(i => i.Element is not null).Select(i => i.Element).Order());   // WP-9 niewymagany
        Assert.Equal("Potwierdzenie wymaga komentarza.", service.Confirm(pin.PinId, 4, "").Summary);

        // Finansista zatwierdza WP-2 w panelu etapu; WP-3 bez estymacji – akceptacja z komentarzem mimo braku.
        cams.Items[1] = cams.Items[1] with { Status = CamStatuses.Approved };
        service.Confirm(pin.PinId, 4, "WP-3 – CAM na urlopie, ETC z produkcji");

        step = store.Steps(pin.PinId)[3];
        Assert.Equal((RunStepStatuses.Done, 2), (step.Status, step.Warnings));   // podsumowanie + WP-3
        Assert.Contains("estymacje CAM zaakceptowane – zatwierdzone 2 z 3 wymaganych, bez zatwierdzenia 1: WP-3 – CAM na urlopie", step.Comment);
        Assert.Equal(["WP-3"], store.Issues(pin.PinId).Where(i => i.StepNo == 4 && i.Element is not null).Select(i => i.Element));
        Assert.Contains(app.Journal.Recent(5), j => j.Message.Contains("estymacje CAM zaakceptowane"));
    }

    /// <summary>
    /// Uruchomienie ETC: na początku etapu powiadomienie CAM-ów, potem etap czeka na estymacje (WP bez wysłanej estymacji – WARNING);
    /// po wysłaniu brakujących „Sprawdź ponownie” kończy etap i przebieg przechodzi do Zatwierdzenia ETC (Finanse).
    /// </summary>
    [SqlFact]
    public void Start_etc_notifies_cams_and_waits_for_estimates_before_finance_approval()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var store = new SqlRunStore(_database.Sql);
        var templates = new RunTemplateService(new PzlEv.Shared.Utils.Dictionaries.DictionaryService(new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql,
            _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables), app.Journal), store);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved,
            templates.Save(new RunDefinition("U – uruchomienie ETC", ProjectTypes.Internal,
                [.. RunDefinitions.FixedSteps, RunDefinitions.EtcStart(4, RunConditions.Always), RunDefinitions.EtcApproval(5, RunConditions.Always, notify: false)]), isActive: true).Status);
        var cams = new FakeCamReview();
        cams.Items.AddRange([FakeCamReview.Item("WP-1", CamStatuses.Approved), FakeCamReview.Item("WP-2", CamStatuses.Sent), FakeCamReview.Item("WP-3", CamStatuses.ToDo)]);
        var service = new RunService(store, app, ProgramReady(app), cams: () => cams);

        service.Execute("PAF");

        var pin = store.Pins("PAF", 1)[0];
        var steps = store.Steps(pin.PinId);
        Assert.Equal((RunActions.StartEtc, RunStepStatuses.NeedsAction), (steps[3].Action, steps[3].Status));
        Assert.Single(cams.Notified);
        Assert.Equal(["WP-3"], store.Issues(pin.PinId).Where(i => i.StepNo == 4 && i.CheckName == RunService.CamCheck && i.Element is not null).Select(i => i.Element));

        cams.Items[2] = cams.Items[2] with { Status = CamStatuses.Sent };
        service.Rerun(pin.PinId, 4);

        steps = store.Steps(pin.PinId);
        Assert.Equal((RunStepStatuses.Done, RunActions.ApproveEtc, RunStepStatuses.NeedsAction), (steps[3].Status, steps[4].Action, steps[4].Status));
        Assert.Equal("2026-T40", service.CamOpenCycles()["PAF"]);                                 // Zatwierdzenie ETC czeka – cykl nadal otwarty dla CAM-ów
        Assert.All(cams.Notified, n => Assert.False(n.Resend));   // ponowne sprawdzenie – bez ponownej wysyłki do powiadomionych
    }

    /// <summary>
    /// Zatwierdzenie ETC w każdym przebiegu z powiadomieniem – program tygodniowy: cykl estymacji to tydzień przebiegu, na początku etapu
    /// e-mail do CAM-ów (wynik na CAM-a, brak adresu – WARNING), potem etap czeka na Finanse; akceptacja zachowuje wyniki powiadomień.
    /// Zatwierdzenie ETC przebiegu zamykającego (miesięczne) w tygodniu bez zamknięcia – pominięte, bez powiadomień.
    /// </summary>
    [SqlFact]
    public void Etc_approval_notifies_cams_in_weekly_cycle_and_monthly_one_is_skipped_mid_period()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var store = new SqlRunStore(_database.Sql);
        var templates = new RunTemplateService(new PzlEv.Shared.Utils.Dictionaries.DictionaryService(new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql,
            _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables), app.Journal), store);
        var definition = new RunDefinition("T – tygodniowy CAM", ProjectTypes.Internal, [.. RunDefinitions.FixedSteps, RunDefinitions.EtcApproval(4, RunConditions.Always)]);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved, templates.Save(definition, isActive: true).Status);
        var cams = new FakeCamReview();
        var service = new RunService(store, app, ProgramReady(app), cams: () => cams);
        Assert.Empty(service.CamOpenCycles());                                                     // bez przebiegu – CAM nie widzi WP programu

        service.Execute("PAF");

        var pin = store.Pins("PAF", 1)[0];
        Assert.Equal("2026-T40", service.CamOpenCycles()["PAF"]);                                 // przebieg w etapie ETC – CAM widzi WP w cyklu przebiegu
        Assert.False(store.RunWeek(pin.RunId).IsClosing);                                         // 2026-10-02 – tydzień 40, nie zamyka okresu
        Assert.Equal([("2026-T40", (long?)pin.PinId, false)], cams.Notified);                     // cykl tygodniowy – z szablonu (warunek klocka)
        Assert.Equal(("2026-T40", RunStepStatuses.NeedsAction), (cams.AskedPeriod, store.Steps(pin.PinId)[3].Status));   // stan estymacji – ten sam cykl; czeka na Finanse
        var issues = store.Issues(pin.PinId).Where(i => i.StepNo == 4).ToList();
        Assert.Contains(issues, i => i.CheckName == RunService.CamNotifyCheck && i.Element is null
                                     && i.Message == "Powiadomienia CAM – cykl 2026-T40: wysłane 1 · powiadomieni wcześniej w cyklu: 1");
        Assert.Contains(issues, i => i.CheckName == RunService.CamNotifyCheck && i.Element == "0577" && i.Level == CheckLevel.Warning && i.Message.StartsWith("Jan Lis: brak adresu"));
        Assert.Contains(issues, i => i.CheckName == RunService.CamCheck && i.Message.StartsWith("Estymacje CAM 2026-T40"));
        service.Confirm(pin.PinId, 4, "ETC zatwierdzone przez Finanse");
        Assert.Equal(RunStepStatuses.Done, store.Steps(pin.PinId)[3].Status);
        Assert.Equal(3, store.Issues(pin.PinId).Count(i => i.StepNo == 4 && i.CheckName == RunService.CamNotifyCheck));   // powiadomienia zostają po akceptacji
        Assert.False(service.CamOpenCycles().ContainsKey("PAF"));                                 // przebieg zakończony – cykl zamknięty

        // Cykl miesięczny (przebieg zamykający) – w tygodniu bez zamknięcia etap pominięty, bez powiadomień.
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved,
            templates.Save(definition with { Steps = [.. RunDefinitions.FixedSteps, RunDefinitions.EtcApproval(4)] }, isActive: true).Status);
        service.Execute("PAF");
        var monthly = store.Pins("PAF", 1)[0];
        Assert.Equal(RunStepStatuses.Done, store.Steps(monthly.PinId)[3].Status);
        Assert.StartsWith("Etap pominięty – przebieg w środku okresu", Assert.Single(store.Issues(monthly.PinId), i => i.StepNo == 4).Message);
        Assert.Single(cams.Notified);
        Assert.Empty(service.CamOpenCycles());                                                     // etap ETC pominięty – CAM nie widzi WP
    }

    /// <summary>
    /// Zamknięcie okresu (klocek „Zamknięcie okresu”): w środku okresu pominięte; w tygodniu zamykającym czeka na zatwierdzenie – uruchomienie
    /// rozpoczęte przez analityka zatwierdza inna osoba (kontynuacja przebiegu), uruchomienie zostaje zamrożone: ponowne wykonanie, potwierdzenie
    /// i nowe uruchomienie w tym tygodniu odrzucone; „Otwórz zamknięcie” z komentarzem zdejmuje blokadę. Dziennik przebiegu – zdarzenia z kodem przebiegu.
    /// </summary>
    [SqlFact]
    public void Period_close_freezes_the_run_until_reopened_with_a_comment()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var store = new SqlRunStore(_database.Sql);
        var templates = new RunTemplateService(new PzlEv.Shared.Utils.Dictionaries.DictionaryService(new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql,
            _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables), app.Journal), store);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved,
            templates.Save(new RunDefinition("Z – zamknięcie", ProjectTypes.Internal, [.. RunDefinitions.FixedSteps, RunDefinitions.PeriodClose(4)]), isActive: true).Status);
        var service = new RunService(store, app, ProgramReady(app));

        service.Execute("PAF");                                                                     // tydzień 40 – w środku okresu
        var mid = store.Pins("PAF", 1)[0];
        Assert.Equal(RunStepStatuses.Done, store.Steps(mid.PinId)[3].Status);
        Assert.StartsWith("Etap pominięty – przebieg w środku okresu", Assert.Single(store.Issues(mid.PinId), i => i.StepNo == 4).Message);
        Assert.False(store.Pin(mid.PinId)!.IsFrozen);

        while (!store.Week(_services.Clock.Now.Date)!.IsClosing)
            _services.Clock.Advance(TimeSpan.FromDays(7));
        service.Execute("PAF");
        var pin = store.Pins("PAF", 1)[0];
        Assert.Equal((RunStepStatuses.NeedsAction, RunStatuses.NeedsAction), (store.Steps(pin.PinId)[3].Status, store.Pin(pin.PinId)!.Status));
        Assert.Equal(@"PZL\analityk", pin.StartedBy);
        var cycle = service.CamCycleCode(pin);                                                     // przebieg miesięczny – okres RRRR-MM
        Assert.Equal(store.RunWeek(pin.RunId).Period, cycle);
        Assert.False(service.CamCycleClosed("PAF", cycle));                                       // czeka na zamknięcie – estymacje z kolorami

        // Kontynuacja przez inną osobę: zatwierdzenie zamknięcia zamraża uruchomienie.
        _services.User.Account = @"PZL\kierownik";
        Assert.Equal("Potwierdzenie wymaga komentarza.", service.Confirm(pin.PinId, 4, " ").Summary);
        service.Confirm(pin.PinId, 4, "Okres zamknięty po przeglądzie");

        var frozen = store.Pin(pin.PinId)!;
        var close = store.Steps(pin.PinId)[3];
        Assert.Equal((true, true, @"PZL\kierownik", true), (frozen.IsFrozenPin, frozen.IsPeriodClose, frozen.FrozenBy, frozen.FinishedAt is not null));   // zakończone
        Assert.Equal((RunStepStatuses.Done, @"PZL\kierownik"), (close.Status, close.ActedBy));
        Assert.Contains($"okres {frozen.Period} zamknięty – uruchomienie zamrożone: Okres zamknięty po przeglądzie", close.Comment);
        Assert.EndsWith(" · zamrożone", frozen.Label);
        Assert.True(service.CamCycleClosed("PAF", cycle));                                        // okres zamknięty – struktura bez kolorów
        Assert.False(service.CamCycleClosed("PAF", "2001-01"));
        Assert.StartsWith("Nie wykonano – Okres", service.Rerun(pin.PinId, 3).Summary);
        Assert.Equal(RunStepStatuses.Done, store.Steps(pin.PinId)[2].Status);
        var refused = service.Execute("PAF");
        Assert.True(refused.Failed);
        Assert.StartsWith($"Nowe uruchomienie odrzucone – Okres {frozen.Period} zamknięty", refused.Summary);
        Assert.Equal(pin.PinId, store.Pins("PAF", 1)[0].PinId);
        Assert.Equal(frozen.PinId, store.FrozenIn("PAF", store.RunWeek(pin.RunId).Year, store.RunWeek(pin.RunId).Week)!.PinId);

        // Otwórz zamknięcie: komentarz wymagany; etap znów czeka, nowe uruchomienie możliwe.
        Assert.Equal("Otwarcie zamknięcia wymaga komentarza.", service.Reopen(pin.PinId, "").Summary);
        service.Reopen(pin.PinId, "Korekta kosztów po zamknięciu");
        var reopened = store.Pin(pin.PinId)!;
        Assert.Equal((false, RunStatuses.NeedsAction), (reopened.IsFrozen, reopened.Status));
        Assert.Equal(RunStepStatuses.NeedsAction, store.Steps(pin.PinId)[3].Status);
        Assert.EndsWith(@"PZL\kierownik – zamknięcie otwarte ponownie: Korekta kosztów po zamknięciu", store.Steps(pin.PinId)[3].Comment);
        Assert.Equal("Uruchomienie nie jest zamrożone.", service.Reopen(pin.PinId, "ponownie").Summary);
        Assert.False(service.CamCycleClosed("PAF", cycle));                                       // otwarte – znów kolory
        service.Execute("PAF");
        Assert.Equal(2, store.Pins("PAF", 1)[0].PinNo);

        var log = service.RunLog(pin.Code);
        Assert.Contains(log, j => j.User == @"PZL\kierownik" && j.Message.Contains($"okres {frozen.Period} zamknięty – uruchomienie zamrożone"));
        Assert.Contains(log, j => j.Message.Contains("zamknięcie okresu") && j.Message.Contains("otwarte ponownie – Korekta kosztów"));
        Assert.Contains(log, j => j.User == @"PZL\analityk" && j.Message.Contains("#1") && j.Message.Contains("rozpoczęty"));
        Assert.All(log, j => Assert.Equal(pin.Code, j.Scope));
        Assert.True(log.Zip(log.Skip(1)).All(p => p.First.Id > p.Second.Id));                     // od najnowszego
    }

    /// <summary>Przypisanie kosztów jak w strukturze (atrapa): element 2DI473001001 → WP-1, pozostałe – bez WP.</summary>
    private sealed class FakeCostAssignment : ICostAssignment
    {
        public IReadOnlyDictionary<string, decimal>? Asked { get; private set; }

        public bool AssignAll { get; set; }

        public CostAssignment Assign(string project, IReadOnlyDictionary<string, decimal> costs)
        {
            Asked = costs;
            return new CostAssignment(costs.Keys.Select(k => AssignAll || k == "2DI473001001"
                ? new CostTarget(k, "WP-1", "0577", "Production", null) : new CostTarget(k, null, null, null, CostGaps.NoWp)).ToList(), null);
        }
    }

    /// <summary>
    /// Łączenie źródeł (klocek): koszt „ev” uruchomienia przypisany do WP jak w strukturze i zapisany w uruchomieniu; suma kontrolna; koszt
    /// bez przypisania – w środku okresu WARNING (potwierdzenie „Kontynuuj bez tych elementów”), w przebiegu zamykającym ERROR; pełne
    /// przypisanie – etap zakończony; bez modułu Projekty – ERROR.
    /// </summary>
    [SqlFact]
    public void Reconciliation_assigns_run_costs_to_wps_and_stops_on_unassigned_cost()
    {
        _database = new TestDatabase(presets: true);
        var app = _services.App(_root, _database.Sql);
        var config = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User), app.Journal);
        var rabit = Assert.Single(config.Locations());
        Assert.True(config.SaveLocation(new LocationInput(rabit.LocationId, rabit.Version, rabit.Name, rabit.Path, Active: false)).Success);
        var import = new ImportService(new SqlImportStore(_database.Sql), app);
        Directory.CreateDirectory(app.Config.ImportFolder);
        File.Copy(TestServices.TestData("RABIT", "ACTUALS_PAF_01.csv"), Path.Combine(app.Config.ImportFolder, "ACTUALS_PAF_01.csv"));
        Assert.Equal(FileDecisions.Imported, Assert.Single(import.Run().Files).Decision);
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI473", "PAF2", null);
        foreach (var element in new[] { "2DI473001001", "2DI473001002", "2DI473001003" })   // migracja 063: koszty programu – elementy struktury
            tree.AddElement(root.Key, element, element, null);
        Assert.True(new SqlProjectStore(_database.Sql, _services.Clock, _services.User).Create("PAF", "PAF", ProjectTypes.Internal, tree).Success);
        var store = new SqlRunStore(_database.Sql);
        var templates = new RunTemplateService(new PzlEv.Shared.Utils.Dictionaries.DictionaryService(new PzlEv.Shared.Utils.Dictionaries.SqlDictionaryStore(_database.Sql,
            _services.Clock, _services.User, PzlEv.Shared.Utils.Dictionaries.GlobalDictionaries.Tables), app.Journal), store);
        Assert.Equal(PzlEv.Shared.Models.Dictionaries.SaveStatus.Saved,
            templates.Save(new RunDefinition("Ł – łączenie", ProjectTypes.Internal, [.. RunDefinitions.FixedSteps, RunDefinitions.Reconciliation(4)]), isActive: true).Status);
        var costs = new FakeCostAssignment();
        var imports = ProgramReady(app);
        var service = new RunService(store, app, imports, costs: () => costs);

        service.Execute("PAF");                                                                     // tydzień 40 – w środku okresu

        var pin = store.Pins("PAF", 1)[0];
        var asked = costs.Asked!;
        Assert.Contains("2DI473001001", asked.Keys);
        Assert.True(asked.Count > 1);                                                               // dane testowe – kilka elementów WBS
        var saved = store.CostAssignment(pin.PinId);
        Assert.Equal(asked.Keys.Order(StringComparer.OrdinalIgnoreCase), saved.Select(r => r.Target.WbsElement));
        Assert.Equal(asked.Values.Sum(), saved.Sum(r => r.Amount));
        Assert.Equal(("WP-1", "0577", "Production"), saved.Where(r => r.Target.WbsElement == "2DI473001001").Select(r => (r.Target.Wp, r.Target.Cam, r.Target.CostCategory)).Single());
        Assert.Equal(RunStepStatuses.NeedsAction, store.Steps(pin.PinId)[3].Status);
        var issues = store.Issues(pin.PinId).Where(i => i.StepNo == 4).ToList();
        var unassigned = asked.Where(c => c.Key != "2DI473001001" && c.Value != 0).ToList();
        Assert.Equal(unassigned.Select(c => c.Key).Order(), issues.Where(i => i.Level == CheckLevel.Warning).Select(i => i.Element).Order());
        Assert.All(issues.Where(i => i.Level == CheckLevel.Warning), i => Assert.EndsWith($"bez przypisania do WP – {CostGaps.NoWp}", i.Message));
        Assert.Contains(issues, i => i.Level == CheckLevel.Pass && i.CheckName == RunService.Coverage && i.Message.Contains("przypisany do 1 WP")
                                     && i.Message.Contains($"({unassigned.Count} elementów – Kontynuuj bez tych elementów"));
        Assert.DoesNotContain(issues, i => i.Message.StartsWith("Suma kontrolna"));
        service.Confirm(pin.PinId, 4, "Elementy do przypisania w przyszłym tygodniu");
        Assert.Equal(RunStepStatuses.Done, store.Steps(pin.PinId)[3].Status);

        // Przebieg zamykający – koszt bez przypisania to ERROR.
        while (!store.Week(_services.Clock.Now.Date)!.IsClosing)
            _services.Clock.Advance(TimeSpan.FromDays(7));
        service.Execute("PAF");
        var closing = store.Pins("PAF", 1)[0];
        Assert.Equal(RunStepStatuses.Failed, store.Steps(closing.PinId)[3].Status);
        Assert.Equal(unassigned.Count, store.Issues(closing.PinId).Count(i => i.StepNo == 4 && i.Level == CheckLevel.Error));

        // Pełne przypisanie – etap zakończony bez akcji; ponowne wykonanie zastępuje zapisany wynik.
        costs.AssignAll = true;
        service.Rerun(closing.PinId, 4);
        Assert.Equal(RunStepStatuses.Done, store.Steps(closing.PinId)[3].Status);
        Assert.All(store.CostAssignment(closing.PinId), r => Assert.Equal("WP-1", r.Target.Wp));

        // Bez kontraktu (moduł Projekty niedostępny) – ERROR.
        var without = new RunService(store, app, imports);
        without.Rerun(closing.PinId, 4);
        Assert.StartsWith("Łączenie źródeł niedostępne", Assert.Single(store.Issues(closing.PinId), i => i.StepNo == 4).Message);
    }

    [Fact]
    public void Previous_period_stays_open_during_settlement_days()
    {
        Assert.Equal(((2026, 9), (2026, 10)), RunService.Periods("2026-10", new DateTime(2026, 10, 2)));
        Assert.Equal(((2026, 10), (2026, 10)), RunService.Periods("2026-10", new DateTime(2026, 10, 9)));
        Assert.Equal(((2025, 12), (2026, 1)), RunService.Periods("2026-01", new DateTime(2026, 1, 5)));
    }

    public void Dispose()
    {
        _database?.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}
