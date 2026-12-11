using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Files;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Magazyn projektów i serwis projektu na bazie testowej (TestDatabase); scenariusz 1 z docs/funkcjonalnosc.md.</summary>
public sealed class ProjectStoreAndServiceTests : IDisposable
{
    private readonly TestServices _services = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pzlev-" + Guid.NewGuid().ToString("N"));
    private readonly TestDatabase? _database;
    private readonly IProjectStore _store = null!;
    private readonly IDictionaryStore _dictionaries = null!;
    private readonly ProjectService _service = null!;

    public ProjectStoreAndServiceTests()
    {
        Directory.CreateDirectory(_root);
        if (TestDatabase.ConnectionString is null)   // bez bazy testy są pominięte (SqlFact)
            return;
        _database = new TestDatabase();
        _store = new SqlProjectStore(_database.Sql, _services.Clock, _services.User);
        _dictionaries = new SqlDictionaryStore(_database.Sql, _services.Clock, _services.User, [.. GlobalDictionaries.Tables, .. ProjectDictionaries.Tables]);
        _service = new ProjectService(_store, _dictionaries, new SqlJournal(_database.Sql, _services.Clock, _services.User),
            new ProjectFolders(Path.Combine(_root, "Projekty")), null);
    }

    public void Dispose()
    {
        _database?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private static PoTree Objectives() => PerformanceObjectivesReader.Read(TestServices.TestData("Projekty", "PO_M28.xlsx")).Tree;

    private static string Dictionaries => TestServices.TestData("Projekty", "Slowniki_M28.xlsx");

    [SqlFact]
    public void Created_project_reads_back_with_tree()
    {
        var tree = Objectives();
        tree.AddVirtual(tree.Nodes.Single(n => n.WbsElement == "4D06WP").Key, "Grupa raportowa");

        Assert.True(_store.Create("M28", "M28 – modernizacja", ProjectTypes.Internal, tree).Success);

        var project = _store.Find("M28")!;
        Assert.Equal(("M28 – modernizacja", ProjectTypes.Internal, 1), (project.Name, project.Type, project.Version));
        var read = _store.Objectives("M28");
        Assert.Equal(tree.Flatten().Select(x => (x.Depth, x.Node.WbsElement, x.Node.Name, x.Node.LegacyWbs, x.Node.IsVirtual)),
            read.Flatten().Select(x => (x.Depth, x.Node.WbsElement, x.Node.Name, x.Node.LegacyWbs, x.Node.IsVirtual)));
        Assert.All(read.Nodes, n => Assert.Equal(1, n.Version));
        Assert.Single(_store.Projects());
    }

    [SqlFact]
    public void Project_with_existing_code_is_rejected()
    {
        Assert.True(_store.Create("M28", "Pierwszy", ProjectTypes.Internal, new PoTree()).Success);

        var second = _store.Create("M28", "Drugi", ProjectTypes.Sac, new PoTree());

        Assert.False(second.Success);
        Assert.Contains("już istnieje", second.Conflict);
        Assert.Equal("Pierwszy", _store.Find("M28")!.Name);
        Assert.Contains(_service.ValidateBasics("M28", "Drugi", ProjectTypes.Sac), i => i.Level == CheckLevel.Error && i.Message.Contains("już istnieje"));
    }

    [SqlFact]
    public void Ces_element_belongs_to_one_project()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);

        var other = new PoTree();
        other.AddElement(null, "4D06WP.RA", "ten sam element", null);
        var rejected = _store.Create("S70I", "S70i", ProjectTypes.Sac, other);

        Assert.False(rejected.Success);
        Assert.Contains("4D06WP.RA (M28)", rejected.Conflict);
        Assert.Null(_store.Find("S70I"));
        Assert.Equal("M28", _store.WbsOwners("S70I")["4d06wp.ra"]);
        Assert.Contains(_service.ValidateObjectives("S70I", other), i => i.Level == CheckLevel.Error && i.Message.Contains("M28"));
    }

    [SqlFact]
    public void Objectives_changes_keep_history_and_detect_conflicts()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var tree = _store.Objectives("M28");
        var root = tree.Nodes.Single(n => n.WbsElement == "4D06WP");
        var group = tree.AddVirtual(root.Key, "Inżynieria");
        tree.Move(tree.Nodes.Single(n => n.WbsElement == "4D06WP000001").Key, group.Key);
        tree.Find(tree.Nodes.Single(n => n.WbsElement == "4D06WP.RA").Key)!.Name = "Kabina – zmieniona nazwa";
        tree.Remove(tree.Nodes.Single(n => n.WbsElement == "4D06WP000004").Key);
        var stale = _store.Objectives("M28");

        var saved = _store.SaveObjectives("M28", tree);

        Assert.True(saved.Success, saved.Conflict);
        Assert.Equal((1, 1), (saved.Added, saved.Removed));
        Assert.True(saved.Updated >= 2);
        var read = _store.Objectives("M28");
        Assert.Equal(8, read.Nodes.Count);
        Assert.Equal("Inżynieria", read.Find(read.Nodes.Single(n => n.WbsElement == "4D06WP000001").ParentKey!.Value)!.Name);
        Assert.Equal(2, read.Nodes.Single(n => n.WbsElement == "4D06WP.RA").Version);
        Assert.Equal(new StoreResult(true, null, 0, 0, 0), _store.SaveObjectives("M28", read));

        stale.Find(stale.Nodes.Single(n => n.WbsElement == "4D06WP.RA").Key)!.Name = "zmiana na starej wersji";
        var conflict = _store.SaveObjectives("M28", stale);
        Assert.False(conflict.Success);
        Assert.Contains("odśwież", conflict.Conflict);
        Assert.Contains("zapisano już z Twojego konta", conflict.Conflict);   // ten sam użytkownik – starsza wersja robocza, nie „ktoś inny”
    }

    [SqlFact]
    public void Cam_task_progress_creates_new_versions_and_rejects_stale_version()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var tree = _store.Objectives("M28");
        var element = tree.Nodes.Single(n => n.WbsElement == "4D06WP.RA");
        StructureTask[] tasks =
        [
            new() { Key = -1, ParentKey = element.Key, Name = "Projekt", Weight = 60 },
            new() { Key = -2, ParentKey = element.Key, Name = "Wykonanie", Weight = 40, SortOrder = 1 },
        ];
        Assert.True(_store.SaveObjectives("M28", tree, tasks).Success);
        var read = _store.Tasks("M28");

        // Postęp od CAM-a: % i Actual Finish jednego zadania – nowa wersja tylko zmienionego; nazwa, waga i rodzic bez zmian.
        var done = read.Single(t => t.Name == "Projekt").Copy();
        done.PercentComplete = 100;
        done.ActualFinish = new DateOnly(2026, 12, 11);
        var same = read.Single(t => t.Name == "Wykonanie").Copy();
        var saved = _store.SaveTaskProgress("M28", [done, same]);

        Assert.True(saved.Success, saved.Conflict);
        Assert.Equal(1, saved.Updated);
        var after = _store.Tasks("M28");
        var project = after.Single(t => t.Name == "Projekt");
        Assert.Equal((2, 100m, new DateOnly(2026, 12, 11), 60m, element.NodeId), (project.Version, project.PercentComplete, project.ActualFinish, project.Weight, project.ParentKey));
        Assert.Equal(1, after.Single(t => t.Name == "Wykonanie").Version);

        // Wersja, z której CAM zaczynał, jest już nieaktualna – konflikt, nic nie zapisano.
        var stale = done.Copy();
        stale.PercentComplete = 50;
        var rejected = _store.SaveTaskProgress("M28", [stale]);
        Assert.False(rejected.Success);
        Assert.Contains("odśwież zadania", rejected.Conflict);
        Assert.Equal(100m, _store.Tasks("M28").Single(t => t.Name == "Projekt").PercentComplete);
    }

    [SqlFact]
    public void Tasks_are_saved_with_structure_keep_history_and_go_with_removed_parent()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var tree = _store.Objectives("M28");
        var root = tree.Nodes.Single(n => n.WbsElement == "4D06WP");
        var group = tree.AddVirtual(root.Key, "Montaż końcowy");   // rodzic – nowy węzeł (klucz ujemny)
        var element = tree.Nodes.Single(n => n.WbsElement == "4D06WP.RA");
        StructureTask[] tasks =
        [
            new() { Key = -1, ParentKey = element.Key, Name = "Projekt", Weight = 60, PercentComplete = 100, BaselineStart = new DateOnly(2026, 3, 1) },
            new() { Key = -2, ParentKey = element.Key, Name = "Wykonanie", Weight = 40, PercentComplete = 50, SortOrder = 1 },
            new() { Key = -3, ParentKey = group.Key, Name = "Odbiór", Weight = 100 },
            new() { Key = -4, ParentP1s = "AC-CAB.6.38", Name = "Kontrola", Weight = 100 },
        ];

        var (issues, saved) = _service.SaveObjectives("M28", tree, tasks);

        Assert.True(saved!.Success, saved.Conflict + string.Join("; ", issues.Select(i => i.Message)));
        var read = _store.Tasks("M28");
        Assert.Equal(4, read.Count);
        var groupId = _store.Objectives("M28").Nodes.Single(n => n.Name == "Montaż końcowy").NodeId;
        Assert.Equal(groupId, read.Single(t => t.Name == "Odbiór").ParentKey);
        Assert.Equal(("AC-CAB.6.38", (long?)null), (read.Single(t => t.Name == "Kontrola").ParentP1s, read.Single(t => t.Name == "Kontrola").ParentKey));
        Assert.Equal(new DateOnly(2026, 3, 1), read.Single(t => t.Name == "Projekt").BaselineStart);
        Assert.Equal(80m, StructureTasks.ParentPercent(read.Where(t => t.ParentKey == element.NodeId)));
        Assert.All(read, t => Assert.Equal(1, t.Version));

        // Suma wag ≠ 100 – ERROR, nic nie zapisano.
        var wrong = read.Select(t => t.Copy()).ToList();
        wrong.Single(t => t.Name == "Wykonanie").Weight = 30;
        var (errors, rejected) = _service.SaveObjectives("M28", _store.Objectives("M28"), wrong);
        Assert.Null(rejected);
        Assert.Contains(errors, i => i.Level == CheckLevel.Error && i.Message.Contains("musi wynosić 100"));

        // Zmiana % Complete – nowa wersja (historia); usunięcie węzła – zadania pod nim zamknięte razem z nim (także bez listy zadań).
        var edited = read.Select(t => t.Copy()).ToList();
        edited.Single(t => t.Name == "Wykonanie").PercentComplete = 100;
        Assert.True(_store.SaveObjectives("M28", _store.Objectives("M28"), edited).Success);
        Assert.Equal(2, _store.Tasks("M28").Single(t => t.Name == "Wykonanie").Version);
        var withoutGroup = _store.Objectives("M28");
        withoutGroup.Remove(withoutGroup.Nodes.Single(n => n.Name == "Montaż końcowy").Key);
        var removed = _store.SaveObjectives("M28", withoutGroup);
        Assert.True(removed.Success, removed.Conflict);
        Assert.Equal(2, removed.Removed);   // węzeł + jego zadanie
        Assert.DoesNotContain(_store.Tasks("M28"), t => t.Name == "Odbiór");

        // Zadanie zmienione w międzyczasie – konflikt.
        var stale = read.Where(t => t.Name != "Odbiór").Select(t => t.Copy()).ToList();
        stale.Single(t => t.Name == "Projekt").Name = "Projekt – stara wersja";
        Assert.False(_store.SaveObjectives("M28", _store.Objectives("M28"), stale).Success);
    }

    [SqlFact]
    public void Scenario_1_new_project_without_dictionaries_then_dictionaries_from_excel()
    {
        // Kreator bez słowników: projekt powstaje (czego wymaga przebieg – reguły walidacji przebiegu).
        var created = _service.Create("M28", "M28 – modernizacja", ProjectTypes.Internal, Objectives(), new Dictionary<string, (string, string?)>(),
            actualsAmount: "ValueRepCur");
        Assert.True(created.Created, string.Join("; ", created.Issues.Select(i => i.Message)));
        Assert.Equal("ValueRepCur", _service.ActualsAmount("M28"));   // zestaw walutowy z kreatora – „Parametry projektu”
        Assert.Contains(created.Steps, s => s.StartsWith("Zestaw walutowy ACTUALS: Report currency / Val.in rep.cur."));
        Assert.True(Directory.Exists(Path.Combine(_root, "Projekty", "M28", "CAM")));
        var project = _service.Find("M28")!;
        var tree = _service.Objectives("M28");

        // Uzupełnienie słowników z Excela (skoroszyt z arkuszami jak w szablonie).
        var context = _service.Context("M28", tree, null, _service.Mapping());
        var wpItem = ProjectDictionaries.Item(ProjectDictionaries.WpCam);
        var wp = _service.PreviewDictionary(wpItem.Code, context, Dictionaries, "M28", ProjectService.FindSheet(Dictionaries, wpItem));
        Assert.False(wp.HasErrors, string.Join("; ", wp.Issues.Select(i => i.Message)));
        Assert.Equal(4, wp.Added.Count);
        Assert.Equal(SaveStatus.Saved, _service.ApplyDictionary(wpItem.Code, context, wp, "M28").Status);

        var withWp = _service.Context("M28", tree, _service.Rows(ProjectDictionaries.WpCam, "M28"), _service.Mapping());
        var planItem = ProjectDictionaries.Item(ProjectDictionaries.ScheduleBudget);
        var plan = _service.PreviewDictionary(planItem.Code, withWp, Dictionaries, "M28", ProjectService.FindSheet(Dictionaries, planItem));
        Assert.False(plan.HasErrors, string.Join("; ", plan.Issues.Select(i => i.Message)));
        Assert.Equal(SaveStatus.Saved, _service.ApplyDictionary(planItem.Code, withWp, plan, "M28").Status);

        var analytic = ProjectService.Analytic(tree, _service.Rows(ProjectDictionaries.WpCam, "M28"), _service.Rows(ProjectDictionaries.ScheduleBudget, "M28"), _service.Mapping());
        Assert.Equal((3, 2250m, 75000.5m), (analytic.WpCount, analytic.BacHours, analytic.BacMaterial));
        Assert.Empty(analytic.ElementsWithoutWp);

        // Usunięcie programu: wszystkie dane programu znikają, folder na dysku zostaje, kod wolny dla nowego programu.
        Assert.Null(_service.Delete("M28"));
        Assert.Null(_service.Find("M28"));
        Assert.Empty(_service.Rows(ProjectDictionaries.WpCam, "M28"));
        Assert.Empty(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.Equal(0, _service.Objectives("M28").ElementCount);
        Assert.Equal("Nie ma programu M28.", _service.Delete("M28"));
        Assert.True(Directory.Exists(Path.Combine(_root, "Projekty", "M28", "CAM")));
    }

    [SqlFact]
    public void Create_with_all_dictionaries_from_one_workbook()
    {
        // Kategorie WBS, Źródła danych i Parametry projektu – słowniki opcjonalne, których arkuszy nie ma w skoroszycie testowym (wczytuje się tylko podane pliki).
        var files = ProjectDictionaries.Items.Where(i => i.Stored && i.Code is not (ProjectDictionaries.WbsCategories or ProjectDictionaries.Sources or ProjectDictionaries.Settings))
            .Select(i => (i.Code, Sheet: ProjectService.FindSheet(Dictionaries, i)))
            .ToDictionary(x => x.Code, x => (Dictionaries, x.Sheet));
        Assert.All(files.Values, f => Assert.NotNull(f.Sheet));

        var created = _service.Create("M28", "M28", ProjectTypes.Sac, Objectives(), files);

        Assert.True(created.Created, string.Join("; ", created.Issues.Select(i => i.Message)));
        Assert.Equal(4, _service.Rows(ProjectDictionaries.WpCam, "M28").Count);
        Assert.Equal(3, _service.Rows(ProjectDictionaries.ScheduleBudget, "M28").Count);
        Assert.Equal(2, _service.Rows(ProjectDictionaries.Exclusions, "M28").Count);
        Assert.Equal("0057100000", _service.Rows(GlobalDictionaries.CostCategory, "M28").Single()["Numer elementu kosztowego"]);
        Assert.Empty(_dictionaries.Current(GlobalDictionaries.CostCategory));   // słownik globalny bez zmian
        Assert.Equal("M28", _store.P1sOwners("S70I")["AC-CAB.6.38.01"]);

        // Łączenie źródeł w przebiegu (ICostAssignment): każdy element kosztów raz – WP z CAM i Cost Category „WP i CAM” albo powód braku;
        // bez PZLPROD – uwaga (bez poddrzew LOG.WBS).
        var costs = Objectives().Flatten().Select(x => x.Node.WbsElement).OfType<string>().Distinct().Append("XXX-SPOZA").ToDictionary(e => e, _ => 1m);
        var assignment = _service.CostTargets("M28", costs);
        var wpCam = _service.Rows(ProjectDictionaries.WpCam, "M28");
        Assert.Equal(costs.Keys.Order(StringComparer.OrdinalIgnoreCase), assignment.Targets.Select(t => t.WbsElement).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(CostGaps.Outside, assignment.Targets.Single(t => t.WbsElement == "XXX-SPOZA").Gap);
        Assert.Contains(assignment.Targets, t => t.Wp is not null);
        Assert.All(assignment.Targets.Where(t => t.Wp is not null), t =>
            Assert.Equal((wpCam.First(r => r["WP"] == t.Wp)["CAM"], (string?)null), (t.Cam, t.Gap)));
        Assert.Contains("PZLPROD", assignment.Note);

        // Ten sam element P1S w drugim projekcie – ERROR.
        var other = new PoTree();
        other.AddElement(null, "4D06WX", "inny", "AC-CAB.6.38");
        var item = ProjectDictionaries.Item(ProjectDictionaries.WpCam);
        var preview = _service.PreviewDictionary(item.Code, _service.Context("S70I", other, null, _service.Mapping()), Dictionaries, "S70I", ProjectService.FindSheet(Dictionaries, item));
        Assert.Contains(preview.Issues, i => i.Level == CheckLevel.Error && i.Message.Contains("należy do programu M28"));
    }

    [SqlFact]
    public void Dictionary_with_errors_blocks_creation()
    {
        var tree = new PoTree();
        tree.AddElement(null, "4D06WP", "kabina", "AC-XYZ");    // elementy P1S ze skoroszytu są poza zakresem
        var item = ProjectDictionaries.Item(ProjectDictionaries.WpCam);

        var outcome = _service.Create("M28", "M28", ProjectTypes.Internal, tree,
            new Dictionary<string, (string, string?)> { [item.Code] = (Dictionaries, ProjectService.FindSheet(Dictionaries, item)) });

        Assert.False(outcome.Created);
        Assert.Contains(outcome.Issues, i => i.Message.Contains("poza zakresem"));
        Assert.Null(_service.Find("M28"));
        Assert.False(Directory.Exists(Path.Combine(_root, "Projekty", "M28")));
    }

    [SqlFact]
    public void P1s_inputs_are_read_once_per_session_until_refresh()
    {
        var first = _service.Mapping();

        Assert.Same(first, _service.Mapping());              // kolejne ekrany nie czytają PZLPROD ponownie
        Assert.NotSame(first, _service.Mapping(refresh: true));
        Assert.Equal("Brak połączenia z PZLPROD (pzl-ev.json, PzlProd)", first.P1sError);
    }

    [SqlFact]
    public void Template_contains_scope_elements_and_reads_back()
    {
        var path = Path.Combine(_root, "szablon.xlsx");
        _service.ExportDictionaries(path, "", Objectives(), P1sInputs.None);

        var sheets = PzlEv.Shared.Utils.Files.TabularFileReader.SheetNames(path);
        Assert.Equal(["WP i CAM", "Harmonogram i budżet", "Kategorie WBS", "Cost Category projektu", "Wykluczenia", "Źródła danych", "Parametry projektu"], sheets);
        var wp = PzlEv.Shared.Utils.Files.TabularFileReader.Read(path, "WP i CAM");
        Assert.Equal(["AC-CAB", "AC-CAB.6.38", "AC-CAB.6.38.01", "AC-CAB.6.38.02", "AC-CAB.6.38.03", "AC-CAB.6.38.03.01"], wp.Rows.Select(r => r[0]));
    }
    /// <summary>Kontrakt modułu CAM (CamWorkPackagesSource): CAM-owie, WP CAM-a ze struktury, zatwierdzona estymacja w „Harmonogram i budżet”.</summary>
    [SqlFact]
    public void Cam_contract_lists_cams_work_packages_and_writes_approved_estimate_to_schedule()
    {
        // Element 4D06WP000002 w drugim programie (element CES należy do jednego programu).
        var objectives = Objectives();
        var moved = objectives.Subtree(objectives.Nodes.Single(n => n.WbsElement == "4D06WP000002").Key).Select(n => n.Key).ToHashSet();
        Assert.True(_store.Create("M28", "M28 – modernizacja", ProjectTypes.Internal, new PoTree(objectives.Nodes.Where(n => !moved.Contains(n.Key)))).Success);
        var other = new PoTree();
        other.AddElement(null, "4D06WP000002", "4D06WP000002", "AC-CAB.6.38.02");   // kod P1S z Legacy WBS
        Assert.True(_store.Create("M29", "M29", ProjectTypes.Internal, other).Success);
        var inputs = _service.Mapping();
        StructureRow RowOf(string project, string wbs) => ProjectService.Structure(_store.Objectives(project), inputs,
            _service.Rows(ProjectDictionaries.WpCam, project), _service.Rows(ProjectDictionaries.ScheduleBudget, project)).Rows.Single(r => r.WbsElement == wbs);
        StructureRow Row(string wbs) => RowOf("M28", wbs);
        Assert.True(_service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"),
            new Dictionary<string, string?> { [StructureEdits.Wp] = "true", [StructureEdits.Cam] = "e123456" }).Saved);
        var otherWp = _service.SaveStructureEdit("M29", inputs, RowOf("M29", "4D06WP000002"),
            new Dictionary<string, string?> { [StructureEdits.Wp] = "true", [StructureEdits.Cam] = "e123456" });
        Assert.True(otherWp.Saved, otherWp.Message);
        Assert.True(_service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"),
            new Dictionary<string, string?> { [StructureEdits.BacHours] = "1000", [StructureEdits.Bac] = "150000", [StructureEdits.Start] = "2026-01-05",
                [StructureEdits.Finish] = "2027-12-31" }).Saved);
        var source = new CamWorkPackagesSource(_service);

        Assert.Equal([new CamPerson("e123456", "e123456")], source.Cams());   // CAM spoza słownika Osoby – numer
        Assert.Equal(["M28", "M29"], source.WorkPackages("E123456").Select(w => w.Project).Order());
        Assert.Equal(["M28", "M29"], source.ProjectWorkPackages(null).Select(w => w.Project).Order());   // WP z CAM-em wszystkich programów
        Assert.Equal(("M29", false), (Assert.Single(source.ProjectWorkPackages("m29")).Project, source.ProjectWorkPackages("M29")[0].Finished));
        var wp = Assert.Single(source.WorkPackages("E123456"), w => w.Project == "M28");
        Assert.Equal(("M28", "M28 – modernizacja", "AC-CAB.6.38.01", 1000m, 150000m, "2027-12-31", false),
            (wp.Project, wp.ProjectName, wp.Wp, wp.BacHours, wp.Bac, wp.BaselineFinish, wp.Production));
        Assert.Empty(source.WorkPackages("nikt"));

        Assert.Null(source.ApplyEstimate("M28", "AC-CAB.6.38.01", 420.5m, 1234.567m, null, new DateOnly(2026, 2, 1), new DateOnly(2028, 3, 31)));
        var budget = Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.Equal(("420.5", "1234.57", "2026-02-01", "2028-03-31", "1000"),
            (budget["ETC HOURS"], budget["ETC MATERIAL"], budget["Forecast Start"], budget["Forecast Koniec"], budget["BAC HOURS"]));   // budżet bez zmian
        Assert.Equal((420.5m, "2028-03-31"), (Row("4D06WP000001").EtcHours, Row("4D06WP000001").ForecastFinish));
        Assert.Null(budget["Actual Start"]);                                                            // bez dat rzeczywistych – bez zmian

        // Sesje struktury programu (wspólne z ekranem programu): te same WP co odczyt bez sesji; koszty i produkcja – z pamięci sesji,
        // słowniki programu – bieżące (zatwierdzona estymacja widoczna od razu); refresh – koszty od nowa.
        var sessions = new System.Collections.Concurrent.ConcurrentDictionary<string, StructureSession>(StringComparer.OrdinalIgnoreCase);
        var cached = new CamWorkPackagesSource(_service, code => sessions.GetOrAdd(code, c => new StructureSession(_service, c)));
        static IEnumerable<(string, string, decimal, decimal?, string?, bool)> Key(IEnumerable<CamWorkPackage> wps) =>
            wps.Select(w => (w.Project, w.Wp, w.BacHours, w.EtcHours, w.ForecastFinish, w.Finished)).OrderBy(k => k.Project).ThenBy(k => k.Wp);
        // Szybka lista: programy bez danych w sesji – do doczytania (Pending), WP bez produkcji; po odczycie programu – pełne, bez Pending.
        var quick = cached.QuickWorkPackages("E123456");
        Assert.Equal(["M28", "M29"], quick.Pending.Order());
        Assert.Equal(["M28", "M29"], quick.Wps.Select(w => w.Project).Order());
        Assert.Equal(Key(source.WorkPackages("E123456").Where(w => w.Project == "M29")), Key(cached.ProgramWorkPackages("e123456", "m29")));
        Assert.Equal(["M28"], cached.QuickWorkPackages("E123456").Pending);
        Assert.Equal(Key(source.WorkPackages("E123456")), Key(cached.WorkPackages("E123456")));
        Assert.Empty(cached.QuickWorkPackages("E123456").Pending);
        Assert.Equal(["M28", "M29"], cached.QuickWorkPackages("E123456", refresh: true).Pending.Order());
        var costs = sessions["M28"].Costs;
        Assert.Null(source.ApplyEstimate("M28", "AC-CAB.6.38.01", 400m, null, null, null, null));
        Assert.Equal(400m, Assert.Single(cached.WorkPackages("e123456"), w => w.Project == "M28").EtcHours);
        Assert.Same(costs, sessions["M28"].Costs);
        cached.WorkPackages("E123456", refresh: true);
        Assert.NotSame(costs, sessions["M28"].Costs);

        // Daty rzeczywiste podane przez CAM-a – Actual Start / Actual Koniec w strukturze.
        Assert.Null(source.ApplyEstimate("M28", "AC-CAB.6.38.01", 420.5m, 1234.567m, null, null, null, new DateOnly(2026, 1, 12), new DateOnly(2026, 9, 30)));
        budget = Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.Equal(("2026-01-12", "2026-09-30", "2028-03-31"), (budget["Actual Start"], budget["Actual Koniec"], budget["Forecast Koniec"]));
        Assert.Equal(("2026-01-12", "2026-09-30"), (Row("4D06WP000001").ActualStart, Row("4D06WP000001").ActualFinish));
    }

    /// <summary>Stawka godziny WP według roku: Labor Rate × Overhead („Stawki wydziałów”) × przelicznik PLN → waluta programu; inne MPK i lata bez stawki pominięte.</summary>
    [Fact]
    public void Hour_rates_of_mpk_by_year_in_program_currency()
    {
        static DictRow Rate(string mpk, string year, string labor, string? overhead) =>
            new(null, null, new Dictionary<string, string?> { ["MPK"] = mpk, ["Year"] = year, ["Labor Rate"] = labor, ["Overhead"] = overhead });
        var rates = new[] { Rate("W20", "2026", "100", "1.5"), Rate("w20", "2027", "110", null), Rate("W30", "2026", "90", "2"), Rate("W20", "x", "1", "1") };
        var usd = new EtcRates(new Dictionary<string, decimal>(), 2026, "USD", 0.25m, 1, null);

        var byYear = ProjectService.HourRates(rates, "W20", usd);

        Assert.Equal(new Dictionary<int, decimal> { [2026] = 37.5m, [2027] = 27.5m }, byYear);
        Assert.Empty(ProjectService.HourRates(rates, null, usd));
        Assert.Empty(ProjectService.HourRates(rates, "W20", usd with { LaborFactor = null }));   // brak kursu PLN → waluta programu
    }

    [SqlFact]
    public void Structure_edits_are_saved_to_overlay_and_project_dictionaries()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var inputs = _service.Mapping();
        StructureRow Row(string wbs) => ProjectService.Structure(_store.Objectives("M28"), inputs,
            _service.Rows(ProjectDictionaries.WpCam, "M28"), _service.Rows(ProjectDictionaries.ScheduleBudget, "M28")).Rows.Single(r => r.WbsElement == wbs);

        // Nowy WP bez CAM – zapisany (CAM uzupełnia się później), w strukturze brak „WP bez CAM”.
        var withoutCam = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.Wp] = "true" });
        Assert.True(withoutCam.Saved, withoutCam.Message);
        var marked = Assert.Single(_service.Rows(ProjectDictionaries.WpCam, "M28"));
        Assert.Equal(("AC-CAB.6.38.01", null), (marked["WP"], marked["CAM"]));
        Assert.Contains("WP bez CAM", Row("4D06WP000001").Gap);

        var assigned = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"),
            new Dictionary<string, string?> { [StructureEdits.Wp] = "true", [StructureEdits.Cam] = "e123456" });
        Assert.True(assigned.Saved, assigned.Message);
        var wp = Assert.Single(_service.Rows(ProjectDictionaries.WpCam, "M28"));
        Assert.Equal(("AC-CAB.6.38.01", "AC-CAB.6.38.01", "e123456"), (wp["Element P1S"], wp["WP"], wp["CAM"]));
        Assert.Equal([new LookupOption("e123456", "e123456")], ProjectService.PersonOptions(_service.PersonLookups(), _service.Rows(ProjectDictionaries.WpCam, "M28")));   // CAM spoza słownika Osoby

        Assert.True(_service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"),
            new Dictionary<string, string?> { [StructureEdits.BacHours] = "12,5", [StructureEdits.Bac] = "15 000,50", [StructureEdits.Start] = "2026-01-05" }).Saved);
        var budget = Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.Equal(("AC-CAB.6.38.01", "12.5", "15000.5", "2026-01-05"), (budget["WP"], budget["BAC HOURS"], budget["BAC"], budget["Baseline Start"]));
        Assert.Equal(15000.5m, Row("4D06WP000001").Bac);
        Assert.Equal(12.5m, Row("4D06WP000001").BacHours);

        var negative = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.BacHours] = "-1" });
        Assert.False(negative.Saved);
        Assert.Contains("ujemny", negative.Message);

        // Cost Category z listy „Kategorie WBS” projektu; kategoria spoza słownika – zapis z ostrzeżeniem.
        var categories = new[] { "Production", "Programs" }.Select(c => new DictRow(null, null, new Dictionary<string, string?> { ["Cost Category"] = c, ["Opis"] = null })).ToList();
        Assert.Equal(SaveStatus.Saved, _service.SaveDictionary(ProjectDictionaries.WbsCategories, _service.Context("M28", _store.Objectives("M28"), null, inputs), categories, [], "M28").Status);
        Assert.Equal(["Production", "Programs"], _service.CategoryLookups("M28").Select(o => o.Value));
        Assert.Equal(["Production", "Programs"], _service.Context("M28", _store.Objectives("M28"), null, inputs).Categories!.Order());
        var categorized = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.CostCategory] = "Production" });
        Assert.True(categorized.Saved, categorized.Message);
        Assert.Equal(("AC-CAB.6.38.01", "Production"), (Row("4D06WP000001").Wp, Row("4D06WP000001").CostCategory));
        var outside = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.CostCategory] = "Overhead" });
        Assert.True(outside.Saved, outside.Message);
        Assert.Equal("Overhead", Row("4D06WP000001").CostCategory);
        Assert.Equal(["Production", "Programs", "Overhead"], ProjectService.CategoryOptions(_service.CategoryLookups("M28"), _service.Rows(ProjectDictionaries.WpCam, "M28")).Select(o => o.Value));
        var export = Path.Combine(Path.GetTempPath(), $"pzlev-categories-{Guid.NewGuid():N}.xlsx");
        try
        {
            _service.ExportDictionaries(export, "M28", _store.Objectives("M28"), inputs);   // lista kategorii projektu w arkuszu „Listy”
            Assert.Contains("Kategorie WBS", PzlEv.Shared.Utils.Files.TabularFileReader.SheetNames(export));
        }
        finally
        {
            File.Delete(export);
        }

        // Odznaczenie WP – przypisanie i budżet WP usunięte.
        Assert.True(_service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.Wp] = "false" }).Saved);
        Assert.Empty(_service.Rows(ProjectDictionaries.WpCam, "M28"));
        Assert.Empty(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));

        var renamed = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000002"),
            new Dictionary<string, string?> { [StructureEdits.Name] = "technolodzy – zmiana", [StructureEdits.P1s] = "AC-CAB.6.38.02.01" });
        Assert.True(renamed.Saved, renamed.Message);
        var node = _store.Objectives("M28").Nodes.Single(n => n.WbsElement == "4D06WP000002");
        Assert.Equal(("technolodzy – zmiana", "AC-CAB.6.38.02.01", 2), (node.Name, node.LegacyWbs, node.Version));
        Assert.False(_service.SaveStructureEdit("M28", inputs, Row("4D06WP000002"), new Dictionary<string, string?> { [StructureEdits.Name] = " " }).Saved);
    }

    [SqlFact]
    public void Project_dictionaries_are_edited_in_table_and_cost_category_changes_stay_in_project()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var context = _service.Context("M28", _store.Objectives("M28"), null, _service.Mapping());
        static Dictionary<string, string?> Category(string element, string category) =>
            new() { ["Numer elementu kosztowego"] = element, ["Opis"] = "opis", ["Obszar"] = "A", ["Cost Category"] = category };
        var globalSpec = GlobalDictionaries.Get(GlobalDictionaries.CostCategory);
        var dictionaries = new DictionaryService(_dictionaries, new SqlJournal(_database!.Sql, _services.Clock, _services.User));
        Assert.Equal(SaveStatus.Saved, dictionaries.Save(globalSpec,
            [new DictRow(null, null, Category("57100000", "Material")), new DictRow(null, null, Category("61000000", "Labor"))], [], confirmWarnings: true).Status);

        // Cost Category projektu: na początku same pozycje globalne (dziedziczone).
        var rows = _service.EditableRows(GlobalDictionaries.CostCategory, "M28");
        Assert.All(rows, r => Assert.True(r.Inherited));
        Assert.Equal(2, rows.Count);

        // Zmiana jednej linii – zapis jako zmiana projektu (wiersz bez RowId), słownik globalny bez zmian.
        var changed = rows.Single(r => r.Row["Numer elementu kosztowego"] == "0061000000").Row;
        var values = changed.Values.ToDictionary(p => p.Key, p => p.Value);
        values["Cost Category"] = "Subcontract";
        var saved = _service.SaveDictionary(GlobalDictionaries.CostCategory, context, [new DictRow(null, null, values)], [], "M28", confirmWarnings: false);
        Assert.Equal(SaveStatus.Saved, saved.Status);
        rows = _service.EditableRows(GlobalDictionaries.CostCategory, "M28");
        Assert.Equal([("0057100000", "Material", true), ("0061000000", "Subcontract", false)],
            rows.Select(r => (r.Row["Numer elementu kosztowego"], r.Row["Cost Category"], r.Inherited)));
        Assert.Equal(["Material", "Labor"], _dictionaries.Current(GlobalDictionaries.CostCategory).Select(r => r.Values["Cost Category"]));

        // Usunięcie zmiany projektu – wraca pozycja globalna.
        var own = rows.Single(r => !r.Inherited).Row;
        Assert.Equal(SaveStatus.Saved, _service.SaveDictionary(GlobalDictionaries.CostCategory, context, [], [own], "M28").Status);
        rows = _service.EditableRows(GlobalDictionaries.CostCategory, "M28");
        Assert.Equal([("0057100000", "Material"), ("0061000000", "Labor")], rows.Select(r => (r.Row["Numer elementu kosztowego"], r.Row["Cost Category"])));
        Assert.All(rows, r => Assert.True(r.Inherited));

        // Wykluczenia: dodanie, zmiana, usunięcie.
        static Dictionary<string, string?> Exclusion(string ce, string description) =>
            new() { ["Cost Element"] = ce, ["WBS Element"] = null, ["Partner object"] = null, ["Opis"] = description };
        Assert.Equal(SaveStatus.Saved, _service.SaveDictionary(ProjectDictionaries.Exclusions, context,
            [new DictRow(null, null, Exclusion("57100000", "rozliczenie")), new DictRow(null, null, Exclusion("61000000", "IC"))], [], "M28").Status);
        var exclusions = _service.EditableRows(ProjectDictionaries.Exclusions, "M28").Select(r => r.Row).ToList();
        Assert.Equal(2, exclusions.Count);
        var editedValues = exclusions[0].Values.ToDictionary(p => p.Key, p => p.Value);
        editedValues["Opis"] = "rozliczenie – zmiana";
        var edited = exclusions[0] with { Values = editedValues };
        Assert.Equal(SaveStatus.Saved, _service.SaveDictionary(ProjectDictionaries.Exclusions, context, [edited], [exclusions[1]], "M28").Status);
        var left = Assert.Single(_service.Rows(ProjectDictionaries.Exclusions, "M28"));
        Assert.Equal(("0057100000", "rozliczenie – zmiana"), (left["Cost Element"], left["Opis"]));

        // Błąd (brak opisu) – nic nie zapisano.
        var rejected = _service.SaveDictionary(ProjectDictionaries.Exclusions, context, [new DictRow(null, null, Exclusion("70000000", ""))], [], "M28");
        Assert.Equal(SaveStatus.Rejected, rejected.Status);
        Assert.Single(_service.Rows(ProjectDictionaries.Exclusions, "M28"));
    }

    [SqlFact]
    public void Project_dictionary_file_import_skips_empty_template_rows_resolves_cam_names_and_needs_the_sheet()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var (tree, inputs) = (_store.Objectives("M28"), _service.Mapping());
        var dictionaries = new DictionaryService(_dictionaries, new SqlJournal(_database!.Sql, _services.Clock, _services.User));
        Assert.Equal(SaveStatus.Saved, dictionaries.Save(GlobalDictionaries.Get(GlobalDictionaries.Persons),
            [new DictRow(null, null, new Dictionary<string, string?> { ["USRID"] = "e123456", ["Imię i nazwisko"] = "Anna Nowak" })], [], true).Status);
        var context = _service.Context("M28", tree, null, inputs);
        var item = ProjectDictionaries.Item(ProjectDictionaries.WpCam);

        // Szablon z projektu: same klucze – nic do zapisania, bez błędów.
        var template = Path.Combine(_root, "szablon.xlsx");
        _service.ExportDictionaries(template, "M28", tree, inputs);
        var empty = _service.PreviewDictionary(ProjectDictionaries.WpCam, context, template, "M28", ProjectService.FindSheet(template, item));
        Assert.False(empty.HasErrors, string.Join("; ", empty.Issues.Select(i => i.Message)));
        Assert.Empty(empty.Working);

        // Częściowo uzupełniony szablon: CAM wpisany imieniem i nazwiskiem – zapisany USRID; wiersz bez WP pominięty.
        var filled = Path.Combine(_root, "slowniki.xlsx");
        ExcelTableWriter.WriteSheets(filled,
        [
            ("WP i CAM", ["Element P1S", "WP", "CAM", "Cost Category"],
                [new object?[] { "AC-CAB.6.38.01", "WP-1", "Anna Nowak", "Labor" }, new object?[] { "AC-CAB.6.38.02", null, null, null }]),
            ("Inny arkusz", ["x"], []),
        ]);
        var preview = _service.PreviewDictionary(ProjectDictionaries.WpCam, context, filled, "M28", ProjectService.FindSheet(filled, item));
        Assert.False(preview.HasErrors, string.Join("; ", preview.Issues.Select(i => i.Message)));
        var row = Assert.Single(preview.Working);
        Assert.Equal(("WP-1", "e123456"), (row["WP"], row["CAM"]));
        Assert.Contains(preview.Issues, i => i.Message.Contains("samym kluczem"));

        // Skoroszyt z kilkoma arkuszami bez arkusza słownika – błąd zamiast cichego wczytania pierwszego arkusza.
        var missing = _service.PreviewDictionary(ProjectDictionaries.ScheduleBudget, context, filled, "M28",
            ProjectService.FindSheet(filled, ProjectDictionaries.Item(ProjectDictionaries.ScheduleBudget)));
        Assert.True(missing.HasErrors);
        Assert.Contains("kilka arkuszy", missing.Issues.Single().Message);

        // Cost Category projektu: wiersze identyczne ze słownikiem globalnym nie stają się zmianami projektu.
        var globalSpec = GlobalDictionaries.Get(GlobalDictionaries.CostCategory);
        static Dictionary<string, string?> Category(string element, string category) =>
            new() { ["Numer elementu kosztowego"] = element, ["Opis"] = "opis", ["Obszar"] = "A", ["Cost Category"] = category };
        dictionaries.Save(globalSpec, [new DictRow(null, null, Category("57100000", "Material")), new DictRow(null, null, Category("61000000", "Labor"))], [], true);
        var categories = Path.Combine(_root, "cc.xlsx");
        ExcelTableWriter.Write(categories, "Cost Category projektu", ["Numer elementu kosztowego", "Opis", "Obszar", "Cost Category"],
            [new object?[] { "0057100000", "opis", "A", "Material" }, new object?[] { "61000000", "opis", "A", "Subcontract" }]);
        var own = _service.PreviewDictionary(GlobalDictionaries.CostCategory, context, categories, "M28", null);
        Assert.Equal(["0061000000"], own.Working.Select(r => r["Numer elementu kosztowego"]));
        Assert.Contains(own.Issues, i => i.Message.Contains("identyczne ze słownikiem globalnym"));
    }

    [SqlFact]
    public void Structure_edits_of_many_rows_are_saved_together_and_invalid_rows_do_not_block_valid_ones()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var inputs = _service.Mapping();
        ProjectStructure Read() => ProjectService.Structure(_store.Objectives("M28"), inputs,
            _service.Rows(ProjectDictionaries.WpCam, "M28"), _service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        // Liście z kodem P1S bez WP – żaden nie leży pod innym (każdy WP ma własny budżet).
        var free = Read().Rows.Where(r => r.P1s is not null && r.Wps.Count == 0 && !r.HasChildren).Take(3).ToList();
        Assert.True(free.Count >= 2);

        // Kilka WP zaznaczonych naraz (bez CAM) – jeden zapis „WP i CAM”.
        var marked = _service.SaveStructureEdits("M28", inputs,
            free.Select(r => new StructureEdit(r.Id, r, new Dictionary<string, string?> { [StructureEdits.Wp] = "true" })).ToList());
        Assert.All(marked, r => Assert.True(r.Saved, r.Message));
        var wpCam = _service.Rows(ProjectDictionaries.WpCam, "M28");
        Assert.Equal(free.Count, wpCam.Count);
        Assert.All(wpCam, r => Assert.Null(r["CAM"]));
        Assert.Equal(free.Count, wpCam.Select(r => r.RowId).Distinct().Count());   // identyfikatory z jednego zakresu sekwencji

        // Budżet w paczce: poprawny wiersz zapisany, błędny (ujemny) – odrzucony z komunikatem, nie blokuje poprawnego.
        var rows = Read().Rows;
        var (a, b) = (rows.Single(r => r.Id == free[0].Id), rows.Single(r => r.Id == free[1].Id));
        var budget = _service.SaveStructureEdits("M28", inputs,
        [
            new StructureEdit(a.Id, a, new Dictionary<string, string?> { [StructureEdits.BacHours] = "10", [StructureEdits.Bac] = "1000" }),
            new StructureEdit(b.Id, b, new Dictionary<string, string?> { [StructureEdits.BacHours] = "-1" }),
        ]);
        Assert.True(budget.Single(r => r.Id == a.Id).Saved);
        var rejected = budget.Single(r => r.Id == b.Id);
        Assert.False(rejected.Saved);
        Assert.Contains("ujemny", rejected.Message);
        var schedule = Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.Equal((a.BudgetWp ?? a.P1s, "10", "1000", null), (schedule["WP"], schedule["BAC HOURS"], schedule["BAC"], schedule["Waluta"]));   // bez ACTUALS – waluta nieznana

        // Waluta projektu znana – zapisana przy zmienionej kwocie (kolumna Currency), zmiana samej daty jej nie zmienia.
        var context = _service.Context("M28", _store.Objectives("M28"), _service.Rows(ProjectDictionaries.WpCam, "M28"), inputs) with { Currency = "PLN" };
        var withBac = schedule with { Values = new Dictionary<string, string?>(schedule.Values) { ["BAC"] = "1200" } };
        Assert.Equal(SaveStatus.Saved, _service.SaveDictionary(ProjectDictionaries.ScheduleBudget, context, [withBac], [], "M28").Status);
        schedule = Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.Equal(("1200", "PLN"), (schedule["BAC"], schedule["Waluta"]));
        var withDate = schedule with { Values = new Dictionary<string, string?>(schedule.Values) { ["Baseline Start"] = "2026-01-05" } };
        Assert.Equal(SaveStatus.Saved, _service.SaveDictionary(ProjectDictionaries.ScheduleBudget, context with { Currency = "USD" }, [withDate], [], "M28").Status);
        Assert.Equal("PLN", Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"))["Waluta"]);

        // Odznaczenie kilku WP naraz – przypisania i harmonogram usunięte jednym zapisem na słownik.
        rows = Read().Rows;
        var unmarked = _service.SaveStructureEdits("M28", inputs,
            free.Select(f => rows.Single(r => r.Id == f.Id)).Select(r => new StructureEdit(r.Id, r, new Dictionary<string, string?> { [StructureEdits.Wp] = "false" })).ToList());
        Assert.All(unmarked, r => Assert.True(r.Saved, r.Message));
        Assert.Empty(_service.Rows(ProjectDictionaries.WpCam, "M28"));
        Assert.Empty(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
    }

    /// <summary>Struktura pobrana do Excela, uzupełniona (WP, budżet, daty) i wczytana jednym plikiem – zapis do obu słowników.</summary>
    [SqlFact]
    public void Structure_file_filled_in_excel_saves_wp_and_schedule()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var inputs = _service.Mapping();
        ProjectStructure Read() => ProjectService.Structure(_store.Objectives("M28"), inputs,
            _service.Rows(ProjectDictionaries.WpCam, "M28"), _service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        var free = Read().Rows.Where(r => r.P1s is not null && r.Wps.Count == 0 && !r.HasChildren).Take(2).ToList();
        Assert.Equal(2, free.Count);
        var path = Path.Combine(_root, "M28_struktura.xlsx");
        _service.ExportStructure(path, "M28", Read(), []);
        using (var workbook = new ClosedXML.Excel.XLWorkbook(path))
        {
            var sheet = workbook.Worksheet("Struktura");
            var header = ProjectService.StructureHeaders.ToList();
            foreach (var (row, hours) in free.Zip(new[] { 10, 20 }))
            {
                var line = sheet.RowsUsed().Single(r => r.Cell(header.IndexOf("Legacy Element (P1S)") + 1).GetString() == row.P1s).RowNumber();
                sheet.Cell(line, header.IndexOf("WP") + 1).Value = "x";
                sheet.Cell(line, header.IndexOf("BAC Hours") + 1).Value = hours;
                sheet.Cell(line, header.IndexOf("Baseline Start") + 1).Value = new DateTime(2026, 3, 1);
            }
            workbook.Save();
        }

        var file = _service.ReadStructureFile(path, "M28", Read());
        Assert.Equal(2, file.Edits.Count);
        Assert.All(_service.SaveStructureEdits("M28", inputs, file.Edits), r => Assert.True(r.Saved, r.Message));

        Assert.Equal(free.Select(r => r.P1s).Order(), _service.Rows(ProjectDictionaries.WpCam, "M28").Select(r => r["WP"]).Order());
        var schedule = _service.Rows(ProjectDictionaries.ScheduleBudget, "M28").OrderBy(r => r["BAC HOURS"]).ToList();
        Assert.Equal([("10", "2026-03-01"), ("20", "2026-03-01")], schedule.Select(r => (r["BAC HOURS"], r["Baseline Start"])));
        Assert.Empty(_service.ReadStructureFile(path, "M28", Read()).Edits);   // ponowne wczytanie – bez zmian
    }

    [SqlFact]
    public void Structure_edit_is_not_blocked_by_existing_errors_and_legacy_wbs_with_wp_uses_new_code()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var inputs = _service.Mapping();
        StructureRow Row(string wbs) => ProjectService.Structure(_store.Objectives("M28"), inputs,
            _service.Rows(ProjectDictionaries.WpCam, "M28"), _service.Rows(ProjectDictionaries.ScheduleBudget, "M28")).Rows.Single(r => r.WbsElement == wbs);

        // Wiersz „WP i CAM” poza zakresem projektu (np. po zmianie mapowania) – zapisany bez reguł projektu.
        var dictionaries = new DictionaryService(_dictionaries, new SqlJournal(_database!.Sql, _services.Clock, _services.User));
        Assert.Equal(SaveStatus.Saved, dictionaries.Save(ProjectDictionaries.Base(ProjectDictionaries.WpCam),
            [new DictRow(null, null, new Dictionary<string, string?> { ["Element P1S"] = "XX-POZA.1", ["WP"] = "WP-X", ["CAM"] = "e1", ["Cost Category"] = null })], [], true, "M28").Status);

        // Istniejący błąd innego wiersza nie blokuje zmiany; nowy błąd (element P1S innego projektu) – nadal blokuje.
        Assert.True(_store.Create("S70I", "S70I", ProjectTypes.Internal, new PoTree()).Success);
        Assert.Equal(SaveStatus.Saved, dictionaries.Save(ProjectDictionaries.Base(ProjectDictionaries.WpCam),
            [new DictRow(null, null, new Dictionary<string, string?> { ["Element P1S"] = "AC-CAB.6.38.01", ["WP"] = "WP-S", ["CAM"] = "e1", ["Cost Category"] = null })], [], true, "S70I").Status);
        var owned = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.Wp] = "true" });
        Assert.False(owned.Saved);
        Assert.Contains("należy do programu S70I", owned.Message);
        Assert.Equal(SaveStatus.Saved, dictionaries.Save(ProjectDictionaries.Base(ProjectDictionaries.WpCam), [],
            dictionaries.Load(ProjectDictionaries.Base(ProjectDictionaries.WpCam), "S70I"), true, "S70I").Status);
        var assigned = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"),
            new Dictionary<string, string?> { [StructureEdits.Wp] = "true", [StructureEdits.Cam] = "e123456" });
        Assert.True(assigned.Saved, assigned.Message);
        Assert.Equal(2, _service.Rows(ProjectDictionaries.WpCam, "M28").Count);

        // Legacy WBS i WP w jednym wierszu (wklejenie) – WP przypisany do nowego kodu P1S.
        var both = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000002"), new Dictionary<string, string?>
            { [StructureEdits.P1s] = "AC-CAB.6.38.02.01", [StructureEdits.Wp] = "true", [StructureEdits.Cam] = "e123456" });
        Assert.True(both.Saved, both.Message);
        Assert.Contains(_service.Rows(ProjectDictionaries.WpCam, "M28"), r => r["Element P1S"] == "AC-CAB.6.38.02.01" && r["CAM"] == "e123456");

        // Wklejenie WP z budżetem za jednym razem: nowy WP i jego harmonogram w jednym zapisie wiersza.
        // 4D06WP.02 – najwyższy wiersz z kodem AC-CAB.6.38.03 (dziecko 4D06WP000003 ma ten sam kod – WP tylko w najwyższym, SameCodeAs).
        Assert.NotNull(StructureEdits.WpBlocked(Row("4D06WP000003")));
        var pasted = _service.SaveStructureEdit("M28", inputs, Row("4D06WP.02"), new Dictionary<string, string?>
            { [StructureEdits.Wp] = "true", [StructureEdits.Cam] = "e123456", [StructureEdits.BacHours] = "40", [StructureEdits.Start] = "2026-02-01" });
        Assert.True(pasted.Saved, pasted.Message);
        var newWp = Row("4D06WP.02");
        Assert.Equal((40m, "2026-02-01"), (newWp.BacHours, newWp.Start));
        Assert.True(newWp.OwnsBudget);
        Assert.True(_service.SaveStructureEdit("M28", inputs, newWp, new Dictionary<string, string?> { [StructureEdits.Wp] = "false" }).Saved);

        // Cofnięcie wklejenia WP z budżetem: odznaczenie WP i wyczyszczenie budżetu w jednym wierszu – zapisane.
        Assert.True(_service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"), new Dictionary<string, string?> { [StructureEdits.BacHours] = "8" }).Saved);
        Assert.Single(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        var undone = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000001"),
            new Dictionary<string, string?> { [StructureEdits.Wp] = "false", [StructureEdits.Cam] = null, [StructureEdits.BacHours] = null });
        Assert.True(undone.Saved, undone.Message);
        Assert.Empty(_service.Rows(ProjectDictionaries.ScheduleBudget, "M28"));
        Assert.DoesNotContain(_service.Rows(ProjectDictionaries.WpCam, "M28"), r => r["Element P1S"] == "AC-CAB.6.38.01");

        // Usunięcie Legacy WBS razem ze zmianą WP – odrzucone (zapis osobno).
        var cleared = _service.SaveStructureEdit("M28", inputs, Row("4D06WP000002"), new Dictionary<string, string?>
            { [StructureEdits.P1s] = null, [StructureEdits.Cam] = "e999" });
        Assert.False(cleared.Saved);
        Assert.Contains("osobno", cleared.Message);
    }

    [SqlFact]
    public void Overview_reads_saved_indicators_without_building_structure_and_finished_run_saves_them()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var runs = new FakeRuns();
        var service = new ProjectService(_store, _dictionaries, new SqlJournal(_database!.Sql, _services.Clock, _services.User),
            new ProjectFolders(Path.Combine(_root, "Projekty")), null, runs: () => runs);
        var api = new StructureApi(service);
        var overview = new ProjectOverviewService(service, api.Session);

        // Program bez zakończonego przebiegu – przegląd bez wskaźników i bez budowy struktury.
        var empty = overview.Read("M28")!;
        Assert.Null(empty.Indicators);
        Assert.Null(empty.LastRun);
        Assert.Null(api.Session("M28").Structure);

        // Przebieg w toku – nic nie zapisuje.
        runs.Current = Pin(10, 1, RunStatuses.Running);
        Assert.False(overview.SaveAfterRun("M28"));

        // Zakończony – wskaźniki ze struktury programu zapisane; przegląd je czyta.
        runs.Current = Pin(10, 1, RunStatuses.Warnings);
        runs.StepRows.Add(new RunStepRow(10, 1, "Walidacja ACTUALS", "Walidacja", RunStepStatuses.Done, null, null, null, 0, 0, null));
        Assert.True(overview.SaveAfterRun("M28"));
        var first = overview.Read("M28")!;
        Assert.Equal((10L, "2026-T48 #1", RunStatuses.Warnings, _services.User.Account), (first.Indicators!.PinId, first.Indicators.RunLabel, first.Indicators.RunStatus, first.Indicators.SavedBy));
        Assert.Equal(["Operational EV", "Materials", "Financial EV"], first.Indicators.Kpis.Select(g => g.Name));
        Assert.Equal(["structure", "rabit", "production", "currency"], first.Indicators.Statuses.Select(c => c.Key));
        Assert.Null(first.Indicators.Note);
        Assert.Equal("Wszystkie etapy zakończone (1 z 1).", first.Stage);

        // Ponowne zakończenie tego samego uruchomienia – nadpisanie (jeden wiersz na uruchomienie).
        Assert.True(overview.SaveAfterRun("M28"));
        Assert.Equal(10, _store.Indicators("M28")!.PinId);

        // Nowszy przebieg w toku – wskaźniki poprzedniego zakończonego z dopiskiem.
        runs.Current = Pin(11, 2, RunStatuses.Running);
        var open = overview.Read("M28")!;
        Assert.Equal(10, open.Indicators!.PinId);
        Assert.Contains("2026-T48 #2 jeszcze się nie zakończył", open.Indicators.Note);

        // Usunięcie programu (bez trwającego przebiegu) usuwa zapisane wskaźniki.
        runs.Current = null;
        Assert.Null(service.Delete("M28"));
        Assert.Null(_store.Indicators("M28"));
    }

    private static RunPinRow Pin(long pinId, int pinNo, string status) =>
        new(pinId, 5, "2026-T48", "M28", pinNo, DateTimeOffset.Now, "u", null, status, null, null, null, null, 0, 0, null, null);

    /// <summary>Przebiegi programu bez modułu Przebiegi: najnowsze uruchomienie i etapy z testu.</summary>
    private sealed class FakeRuns : IRunLauncher
    {
        public RunPinRow? Current { get; set; }
        public List<RunStepRow> StepRows { get; } = [];

        public event Action<string>? Finished { add { } remove { } }
        public event Action<string, string>? Progress { add { } remove { } }

        public bool IsRunning(string project) => Current?.Status == RunStatuses.Running;
        public IReadOnlyDictionary<string, RunPinRow> Latest() =>
            Current is null ? new Dictionary<string, RunPinRow>() : new Dictionary<string, RunPinRow>(StringComparer.OrdinalIgnoreCase) { [Current.Project] = Current };
        public IReadOnlyList<RunPinRow> Pins(string project, int count) => Current is null ? [] : [Current];
        public IReadOnlyList<RunIssueRow> Issues(long pinId) => [];
        public IReadOnlyList<RunStepRow> Steps(long pinId) => StepRows.Where(s => s.PinId == pinId).ToList();
        public bool CanContinue(long pinId) => false;
        public bool CanConfirm(long pinId, int stepNo) => false;
        public bool CanRerun(long pinId, int stepNo) => false;
        public Task<string?> Start(string project) => Task.FromResult<string?>(null);
        public Task<string?> Continue(string project, long pinId) => Task.FromResult<string?>(null);
        public Task<string?> Confirm(string project, long pinId, int stepNo, string comment) => Task.FromResult<string?>(null);
        public Task<string?> Rerun(string project, long pinId, int stepNo) => Task.FromResult<string?>(null);
    }

    [SqlFact]
    public void Structure_tab_session_is_shared_and_refreshed_after_finished_run()
    {
        Assert.True(_store.Create("M28", "M28", ProjectTypes.Internal, Objectives()).Success);
        var api = new StructureApi(_service);
        var session = api.Session("m28");
        var loaded = session.Load(refresh: false);

        // Ponowne wejście (zakładka, powrót z menu) – ta sama struktura, bez ponownego odczytu kosztów i produkcji.
        Assert.Same(loaded, session.Load(refresh: false));
        Assert.Same(session, api.Session("M28"));

        // „Odśwież” i zakończony przebieg – odczyt od nowa.
        Assert.NotSame(loaded, session.Load(refresh: true));
        var refreshed = session.Structure;
        api.Stale("M28");
        Assert.NotSame(refreshed, session.Load(refresh: false));
    }
}
