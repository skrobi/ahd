using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Files;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Kreator programu na ekranie webowym (trasa /projects/new; dotąd WizardView WPF) – docs/funkcjonalnosc.md, F01: 1. Podstawowe,
/// 2. Performance Objectives, 3. Słowniki programu, 4. Foldery, 5. Podsumowanie i „Utwórz program”. Nakładkę edytuje ekran (jak edytor
/// struktury – objectives/tree.ts) i wysyła ją w każdym wywołaniu; C# trzyma pliki słowników wybrane w oknie pliku (ścieżek nie dostaje
/// ekran) i bazę analityczną do eksportu. Reguły i zapis – te same co kreator WPF (ProjectRules, ObjectivesValidator, ProjectService).
/// </summary>
public sealed class WizardApi(ProjectService service, Func<string, string, string?> saveExcel, Func<string, string?> openExcel)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    private readonly object _gate = new();
    private readonly Dictionary<string, (string Path, string? Sheet)> _files = [];
    private IReadOnlyList<string> _codes = [];
    private IReadOnlyDictionary<string, string> _owners = new Dictionary<string, string>();
    private P1sInputs _mapping = P1sInputs.None;
    private AnalyticBase? _analytic;
    private IReadOnlyList<RunDefinitionHeaderRow> _templates = [];

    public void Register(BridgeRouter router)
    {
        router.Register("Wizard.Start", ct => Task.Run(Start, ct));
        router.Register<WizardBasicsRequest, WizardBasicsView>("Wizard.CheckBasics", (r, _) => Task.FromResult(CheckBasics(r)));
        router.Register<WizardTreeRequest, ObjectivesFileResult>("Wizard.ImportObjectives", (r, ct) => Task.Run(() => Files(() => ImportObjectives()), ct));
        router.Register<WizardTreeRequest, IReadOnlyList<ObjectivesIssue>>("Wizard.ValidateObjectives", (r, _) =>
            Task.FromResult<IReadOnlyList<ObjectivesIssue>>(ObjectivesValidator.Validate(ObjectivesApi.Tree(r.Nodes), Owners()).Select(ObjectivesApi.View).ToList()));
        router.Register<WizardTreeRequest, WizardDictionariesView>("Wizard.Dictionaries", (r, ct) => Task.Run(() => Files(() => Dictionaries(r.Code, r.Nodes, null)), ct));
        router.Register<WizardDictionaryRequest, WizardDictionariesView>("Wizard.LoadDictionary", (r, ct) => Task.Run(() => Files(() => LoadDictionary(r)), ct));
        router.Register<WizardTreeRequest, WizardDictionariesView>("Wizard.LoadWorkbook", (r, ct) => Task.Run(() => Files(() => LoadWorkbook(r)), ct));
        router.Register<WizardDictionaryRequest, WizardDictionariesView>("Wizard.RemoveDictionary", (r, ct) => Task.Run(() =>
        {
            lock (_gate)
                _files.Remove(r.Dictionary);
            return Files(() => Dictionaries(r.Code, r.Nodes, null));
        }, ct));
        router.Register<WizardTreeRequest, ProjectActionResult>("Wizard.DownloadTemplate", (r, ct) => Task.Run(() => Files(() => DownloadTemplate(r)), ct));
        router.Register<ProjectCodeRequest, WizardFoldersView>("Wizard.Folders", (r, ct) => Task.Run(() => Folders(r.Code), ct));
        router.Register<WizardSummaryRequest, WizardSummaryView>("Wizard.Summary", (r, ct) => Task.Run(() => Files(() => Summary(r)), ct));
        router.Register<ProjectCodeRequest, ProjectActionResult>("Wizard.ExportAnalytic", (r, ct) => Task.Run(() => Files(() => ExportAnalytic(r.Code)), ct));
        router.Register<WizardCreateRequest, WizardCreateResult>("Wizard.Create", (r, ct) => Task.Run(() => Files(() => Create(r)), ct));
    }

    /// <summary>Nowy kreator: bez wczytanych plików; kody programów, elementy CES innych nakładek i mapowanie P1S – raz na kreator.</summary>
    public WizardStart Start()
    {
        string? problem = null;
        lock (_gate)
        {
            _files.Clear();
            _analytic = null;
        }
        try
        {
            _codes = service.Projects().Select(p => p.Code).ToList();
            _owners = service.WbsOwners("");
            _mapping = service.Mapping();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Kreator programu – dane początkowe");
            problem = $"Nie udało się wczytać danych z bazy: {ex.Message}";
        }
        try
        {
            _templates = service.RunTemplates();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Szablony przebiegów do kreatora");
            _templates = [];
        }
        var runs = ProjectService.RunTemplateOptions(_templates);
        return new WizardStart(
            ProjectTypes.All.Select(t => new WizardOption(t, ProjectTypes.Label(t), ProjectTypes.Description(t))).ToList(),
            ProjectService.CurrencySetOptions.Select(o => new WizardOption(o.Value, o.Label)).ToList(),
            runs.Select(o => new WizardOption(o.Value, o.Label)).ToList(),
            ProjectTypes.All.ToDictionary(t => t, t => RunDefinitions.DefaultFor(_templates, t) is { } d ? RunDefinitions.AssignmentValue(d) : runs.FirstOrDefault()?.Value),
            problem is null ? _mapping.Describe : "Struktura P1S (PZLPROD) niedostępna.",
            problem);
    }

    public WizardBasicsView CheckBasics(WizardBasicsRequest r)
    {
        var code = ProjectRules.NormalizeCode(r.Code);
        return new WizardBasicsView(code, ProjectRules.ValidateBasics(code, r.Name ?? "", r.Type ?? "", _codes).Select(ObjectivesApi.View).ToList(),
            service.Folders.Preview(code));
    }

    /// <summary>Wczytanie eksportu struktury WBS z SAP – nakładka zastępuje bieżącą (jak edytor kreatora WPF).</summary>
    private ObjectivesFileResult ImportObjectives()
    {
        var path = openExcel("Wczytaj Performance Objectives – eksport struktury WBS z SAP");
        if (path is null)
            return new ObjectivesFileResult(false, "Anulowano – nic nie wczytano.", null, 0);
        var read = service.ReadObjectives(path);
        if (read.HasErrors)
            return new ObjectivesFileResult(false, $"Plik {read.FileName} ma błędy (ERROR) – nic nie wczytano: "
                + string.Join("; ", read.Issues.Where(i => i.Level == CheckLevel.Error).Take(3).Select(i => i.Message)), null, 0);
        var warnings = read.Issues.Where(i => i.Level == CheckLevel.Warning).Take(3).Select(i => i.Message).ToList();
        return new ObjectivesFileResult(true, $"Wczytano {read.FileName}: {read.Tree.ElementCount} elementów CES" + (warnings.Count > 0 ? $" · uwagi: {string.Join("; ", warnings)}" : "") + ".",
            read.Tree.Flatten().Select(x => x.Node).ToList(), read.Tree.Nodes.Count);
    }

    /// <summary>Słowniki globalne (stan) i słowniki programu z podglądem wczytanych plików na bieżącej nakładce.</summary>
    public WizardDictionariesView Dictionaries(string? code, IReadOnlyList<PoNode>? nodes, string? message)
    {
        var tree = ObjectivesApi.Tree(nodes);
        Dictionary<string, (string Path, string? Sheet)> files;
        lock (_gate)
            files = new(_files);
        var previews = files.Count == 0 ? new Dictionary<string, ImportPreview>() : service.PreviewAll(ProjectRules.NormalizeCode(code), tree, files, _mapping);
        var globals = service.GlobalState().Select(g => new WizardGlobalView(g.Name, g.Rows, g.LastChange)).ToList();
        return new WizardDictionariesView(globals, ProjectDictionaries.Items.Select(item =>
        {
            var preview = previews.GetValueOrDefault(item.Code);
            var file = files.TryGetValue(item.Code, out var f) ? $"{Path.GetFileName(f.Path)}{(f.Sheet is null ? "" : $" · arkusz „{f.Sheet}”")}" : "";
            var issues = new List<ObjectivesIssue>();
            if (preview is not null)
            {
                issues.AddRange(preview.Issues.Take(30).Select(ObjectivesApi.View));
                if (preview.Issues.Count > 30)
                    issues.Add(ObjectivesApi.View(Issue.Warning($"… i {preview.Issues.Count - 30} kolejnych")));
            }
            var lines = preview is null ? [] : preview.Added.Take(15).Select(k => $"+ {k}").Concat(preview.Changed.Take(15).Select(c => $"~ {c}"))
                .Concat(preview.Removed.Take(15).Select(k => $"− {k}")).ToList();
            return new WizardDictionaryView(item.Code, item.Name, item.Stored, file,
                preview is null ? "" : $"{preview.Summary} · {preview.Working.Count} wierszy w pliku", preview?.Working.Count ?? 0,
                preview?.Issues.Count(i => i.Level == CheckLevel.Error) ?? 0, issues, lines);
        }).ToList(), message);
    }

    private WizardDictionariesView LoadDictionary(WizardDictionaryRequest r)
    {
        var item = ProjectDictionaries.Items.FirstOrDefault(i => i.Code == r.Dictionary && i.Stored)
                   ?? throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznany słownik programu '{r.Dictionary}'.");
        var path = openExcel($"Wczytaj słownik „{item.Name}” (Excel albo CSV)");
        if (path is null)
            return Dictionaries(r.Code, r.Nodes, "Anulowano – nic nie wczytano.");
        var sheet = ProjectService.FindSheet(path, item);
        lock (_gate)
            _files[item.Code] = (path, sheet);
        return Dictionaries(r.Code, r.Nodes, $"Wczytano „{item.Name}”: {Path.GetFileName(path)}.");
    }

    private WizardDictionariesView LoadWorkbook(WizardTreeRequest r)
    {
        var path = openExcel("Wczytaj słowniki programu – skoroszyt z arkuszami jak w szablonie");
        if (path is null)
            return Dictionaries(r.Code, r.Nodes, "Anulowano – nic nie wczytano.");
        var found = new List<string>();
        foreach (var item in ProjectDictionaries.Items.Where(i => i.Stored))
            if (ProjectService.FindSheet(path, item) is { } sheet)
            {
                lock (_gate)
                    _files[item.Code] = (path, sheet);
                found.Add(item.Name);
            }
        return Dictionaries(r.Code, r.Nodes, found.Count > 0
            ? $"Wczytano arkusze: {string.Join(", ", found)}."
            : "Skoroszyt nie ma arkuszy o nazwach słowników (jak w szablonie) – wczytaj słowniki pojedynczo.");
    }

    private ProjectActionResult DownloadTemplate(WizardTreeRequest r)
    {
        var code = ProjectRules.NormalizeCode(r.Code);
        var tree = ObjectivesApi.Tree(r.Nodes);
        var path = saveExcel("Pobierz szablon słowników programu", $"{(code.Length > 0 ? code : "Program")}_slowniki_programu.xlsx");
        if (path is null)
            return new ProjectActionResult(false, "Anulowano zapis.");
        service.ExportDictionaries(path, "", tree, _mapping);
        return new ProjectActionResult(true, $"Zapisano szablon {Path.GetFileName(path)} – arkusz „WP i CAM” zawiera elementy P1S z zakresu (Legacy WBS i mapowanie nakładki).", path);
    }

    public WizardFoldersView Folders(string? code)
    {
        var c = ProjectRules.NormalizeCode(code);
        var it = service.Folders.ItRequest(c.Length > 0 ? c : "<KOD>");
        return c.Length == 0
            ? new WizardFoldersView("", it, [ObjectivesApi.View(Issue.Error("Podaj kod programu w kroku 1", "Kod"))])
            : new WizardFoldersView(service.Folders.Preview(c), it, service.Folders.CheckBeforeCreate(c).Select(ObjectivesApi.View).ToList());
    }

    private WizardSummaryView Summary(WizardSummaryRequest r)
    {
        var code = ProjectRules.NormalizeCode(r.Code);
        var (name, type) = (r.Name ?? "", r.Type ?? "");
        var tree = ObjectivesApi.Tree(r.Nodes);
        var checks = new List<Issue>();
        checks.AddRange(ProjectRules.ValidateBasics(code, name, type, _codes).Where(i => i.Level == CheckLevel.Error));
        if (tree.ElementCount > 0)
            checks.Add(new Issue(CheckLevel.Pass, $"Performance Objectives: {tree.ElementCount} elementów CES, {tree.VirtualCount} węzłów wirtualnych"));
        checks.AddRange(ObjectivesValidator.Validate(tree, Owners()).Where(i => i.Level == CheckLevel.Error));
        Dictionary<string, (string Path, string? Sheet)> files;
        lock (_gate)
            files = new(_files);
        var previews = files.Count == 0 ? new Dictionary<string, ImportPreview>() : service.PreviewAll(code, tree, files, _mapping);
        foreach (var item in ProjectDictionaries.Items)
            if (previews.GetValueOrDefault(item.Code) is { } p)
                checks.Add(p.HasErrors
                    ? Issue.Error($"{item.Name}: plik z błędami – popraw plik albo usuń wczytanie w kroku 3", item.Name)
                    : new Issue(CheckLevel.Pass, $"{item.Name}: {p.Working.Count} wierszy", item.Name));
        var wp = previews.GetValueOrDefault(ProjectDictionaries.WpCam);
        var plan = previews.GetValueOrDefault(ProjectDictionaries.ScheduleBudget);
        if (code.Length > 0)
            checks.AddRange(service.Folders.CheckBeforeCreate(code).Where(i => i.Level == CheckLevel.Error));
        var analytic = ProjectService.Analytic(tree, wp is { HasErrors: false } ? wp.Working : [], plan is { HasErrors: false } ? plan.Working : [], _mapping,
            service.WizardRates(tree, string.IsNullOrWhiteSpace(r.CurrencySet) ? ProjectService.CurrencySetOptions[0].Value : r.CurrencySet));
        lock (_gate)
            _analytic = analytic;
        checks.Add(ObjectivesMapping.Check(tree, _mapping));
        if (analytic.ElementsWithoutWp.Count > 0)
            checks.Add(Issue.Warning($"Elementy nakładki bez WP: {string.Join(", ", analytic.ElementsWithoutWp.Take(15))}{(analytic.ElementsWithoutWp.Count > 15 ? "…" : "")}", "baza analityczna"));
        foreach (var gap in analytic.CurrencyGaps ?? [])
            checks.Add(Issue.Warning(gap, "baza analityczna"));
        if (analytic.WpsWithoutBudget.Count > 0)
            checks.Add(Issue.Warning($"WP bez budżetu: {string.Join(", ", analytic.WpsWithoutBudget.Take(15))}", "baza analityczna"));
        var currency = analytic.Currency ?? "(waluta programu nieznana – brak danych ACTUALS nakładki; kwoty bez przeliczenia)";
        return new WizardSummaryView(
            $"{code} · {name.Trim()} · {(ProjectTypes.IsKnown(type) ? ProjectTypes.Label(type) : "typ nie wybrany")} · folder {service.Folders.PathOf(code)}",
            checks.Select(ObjectivesApi.View).ToList(),
            analytic.Rows.Select(x => new WizardAnalyticRow(x.Depth, x.Name, x.IsVirtual, x.WbsElement, x.P1s, string.Join(", ", x.Wps), string.Join(", ", x.Cams),
                x.BacHours, x.BacMaterial, x.Start, x.Finish, x.Gap)).ToList(),
            analytic.ByCam.Select(c => new WizardCamRow(c.Cam, c.Wps, c.BacHours, c.BacMaterial, c.Start, c.Finish)).ToList(),
            $"Sumy kontrolne: {analytic.WpCount} WP · BAC HOURS {analytic.BacHours:N2} h · BAC MATERIAL {analytic.BacMaterial:N2} {currency} · CAM: {analytic.ByCam.Count}",
            currency);
    }

    private ProjectActionResult ExportAnalytic(string? code)
    {
        AnalyticBase? analytic;
        lock (_gate)
            analytic = _analytic;
        if (analytic is null)
            throw new BridgeException("Stale", "Baza analityczna nie jest przygotowana – przejdź do podsumowania.");
        var c = ProjectRules.NormalizeCode(code);
        var path = saveExcel("Pobierz bazę analityczną", $"{(c.Length > 0 ? c : "Program")}_baza_analityczna.xlsx");
        if (path is null)
            return new ProjectActionResult(false, "Anulowano zapis.");
        service.ExportAnalytic(path, "", analytic);
        return new ProjectActionResult(true, $"Zapisano {Path.GetFileName(path)}.", path);
    }

    private WizardCreateResult Create(WizardCreateRequest r)
    {
        var code = ProjectRules.NormalizeCode(r.Code);
        var tree = ObjectivesApi.Tree(r.Nodes);
        Dictionary<string, (string Path, string? Sheet)> files;
        lock (_gate)
            files = new(_files);
        var outcome = service.Create(code, r.Name ?? "", r.Type ?? "", tree, files, string.IsNullOrWhiteSpace(r.CurrencySet) ? null : r.CurrencySet,
            string.IsNullOrWhiteSpace(r.RunTemplate) ? null : r.RunTemplate);
        Logger.Information("Utworzenie programu {Code}: {Created}", code, outcome.Created);
        if (outcome.Created)
            _codes = [.. _codes, code];
        return new WizardCreateResult(outcome.Created, code, outcome.Steps, outcome.Issues.Select(ObjectivesApi.View).ToList(),
            outcome.Created ? $"Program {code} utworzony." : "Program nie został utworzony – popraw błędy (ERROR) poniżej.");
    }

    private IReadOnlyDictionary<string, string> Owners() => _owners;

    /// <summary>Plik otwarty w innym programie – czytelny komunikat zamiast błędu wewnętrznego.</summary>
    private static T Files<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (FileInUse.Is(ex))
        {
            Logger.Warning("Kreator programu: plik otwarty w innym programie – {Message}", ex.Message);
            throw new BridgeException("Refused", FileInUse.Describe(ex));
        }
    }
}
