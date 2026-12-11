using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Ui;
using PzlEv.Shared.Utils.Ui.Dialogs;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects;

/// <summary>Projekty (F01, F02): lista, kreator projektu z nakładką Performance Objectives i słownikami projektu, ekran projektu z gotowością.</summary>
public sealed class ProjectsModule : IModule
{
    private ProjectService? _service;
    // Sesje struktury programów – wspólne dla ekranu programu (StructureApi) i modułu CAM (CamWorkPackagesSource).
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, StructureSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public string Key => ModuleKeys.Projects;

    public string? NavLabel => "Programy";

    public string Doc => "docs/funkcjonalnosc.md (F01, F02), docs/performance-objectives.md, docs/slowniki.md (rozdz. 3–7)";

    // Magazyny: baza MS SQL środowiska – projekty (META_Project, META_PerformanceObjective), słowniki projektu (DICT_*),
    // mapowanie CES ↔ P1S (tylko odczyt); struktura P1S – PZLPROD (pzl-ev.json, PzlProd).
    public void Initialize(AppServices services)
    {
        _service = new ProjectService(
            new SqlProjectStore(services.Sql, services.Clock, services.User),
            new SqlDictionaryStore(services.Sql, services.Clock, services.User, [.. GlobalDictionaries.Tables, .. ProjectDictionaries.Tables]),
            services.Journal,
            new ProjectFolders(services.Config.ProjectsFolder),
            services.PzlProd is null ? null : new SqlPzlProdSource(services.PzlProd),
            () => services.Contracts.Get<ISourceImport>(),
            () => services.Contracts.Get<IRunLauncher>(),
            () => services.Contracts.Get<IAcwpChanges>(),
            () => services.Contracts.Get<IRunPanels>(),
            () => services.Contracts.Get<ICamReview>());
        services.Contracts.Register<IProjectProcessSource>(new ProjectProcessSource(_service));
        ProjectService projects = _service;
        services.Contracts.Register<ICamWorkPackages>(new CamWorkPackagesSource(projects, code => _sessions.GetOrAdd(code, c => new StructureSession(projects, c))));
        services.Contracts.Register<ICostAssignment>(new CostAssignmentSource(_service));
    }

    /// <summary>
    /// Lista programów i ekran programu (zakładki Wskaźniki, Struktura, Raporty, Słowniki programu, Konfiguracja, Przebieg, Foldery)
    /// i kreator (/projects/new) – ekran webowy (React, trasy „projects”, „projects/&lt;kod&gt;”).
    /// </summary>
    public string? Route => "projects";

    public void RegisterScreen(BridgeRouter router, ModuleContext context)
    {
        var service = _service!;
        var dialogs = new FileDialogs();
        var structure = new StructureApi(service, new StructureUi(
            (title, file) => UiThread.Invoke(() => dialogs.SaveExcel(title, file)),
            title => UiThread.Invoke(() => dialogs.OpenExcel(title)),
            import => UiThread.InvokeAsync(import.SignIn)), _sessions);
        // Wskaźniki – zapisane po zakończonym przebiegu (RUN_Indicators); liczone ze wspólnej sesji struktury programu (jak zakładka Struktura).
        var overview = new ProjectOverviewService(service, structure.Session);
        if (service.Runs is { } finishedRuns)
            finishedRuns.Finished += structure.Stale;
        var api = new ProjectsApi(
            () =>
            {
                var runs = service.Runs?.Latest() ?? new Dictionary<string, RunPinRow>();
                return service.Projects().Select(p => ProjectsApi.Entry(p, runs.GetValueOrDefault(p.Code), service.Folders.PathOf(p.Code))).ToList();
            },
            service.Delete,
            (code, _) => overview.Read(code),
            (code, report) => ExportReport(service, dialogs, code, report),
            code =>
            {
                var created = service.Folders.Create(code);
                return new ProjectActionResult(true, created.Count == 0 ? "Wszystkie foldery programu istnieją." : $"Utworzono foldery: {string.Join(", ", created)}.");
            },
            handler =>
            {
                if (service.Runs is { } runs)
                    runs.Finished += handler;
            },
            // Zakończone uruchomienie przebiegu – wskaźniki liczone i zapisywane w tle, potem zdarzenie Projects.IndicatorsSaved.
            saved =>
            {
                if (service.Runs is { } runs)
                    runs.Finished += code => Task.Run(() => SaveIndicators(overview, code, saved));
            });
        // Zadania (Tasks) – kontrola dat w zakresie rodzica na wierszach wczytanej tabeli struktury (bez tabeli – bez kontroli dat).
        var objectives = new ObjectivesApi(service.Objectives, () => service.Mapping().Describe,
            (code, tree, tasks) => service.ValidateObjectives(code, tree, tasks, structure.LoadedRows(code)),
            (code, tree, tasks) =>
            {
                var saved = service.SaveObjectives(code, tree, tasks, structure.LoadedRows(code));
                if (saved.Result?.Success == true)
                    structure.Invalidate(code);
                return saved;
            },
            service.Tasks);
        // Kreator programu (/projects/new).
        var wizard = new WizardApi(service, (title, file) => UiThread.Invoke(() => dialogs.SaveExcel(title, file)), title => UiThread.Invoke(() => dialogs.OpenExcel(title)));
        var run = new RunApi(() => service.Runs, start => UiThread.InvokeAsync(start));
        // Zakładki „Słowniki programu” i „Konfiguracja”: tabela słownika (DictionaryApi), po zapisie – przebudowa tabeli struktury.
        var dictionaryScope = new ProjectDictionaryScope(service, (code, _) => structure.Invalidate(code));
        var dictionaries = new DictionaryApi(dictionaryScope, new DictionaryUi(
            (title, file) => UiThread.Invoke(() => dialogs.SaveExcel(title, file)),
            title => UiThread.Invoke(() => dialogs.OpenExcel(title))));
        api.Register(router);
        run.Register(router);
        structure.Register(router);
        structure.RegisterFiles(router);
        objectives.Register(router);
        wizard.Register(router);
        dictionaries.Register(router);
        dictionaryScope.Register(router);
        // Nowa definicja źródła (Konfiguracja → Źródła danych, okno parametrów przebiegu) – mostek modułu Administracja.
        context.Services.Contracts.Get<ISourceDefinitionEditor>()?.Register(router);
        // „Zmiany ACWP” (/projects/<kod>/acwp) – mostek modułu Przebiegi.
        service.AcwpChanges?.Register(router, (title, file) => UiThread.Invoke(() => dialogs.SaveExcel(title, file)));
        // Szczegóły przebiegu zakładki Przebieg (Runs.*) – mostek modułu Przebiegi.
        service.RunPanels?.Register(router, (title, file) => UiThread.Invoke(() => dialogs.SaveExcel(title, file)), start => UiThread.InvokeAsync(start));
    }

    private static void SaveIndicators(ProjectOverviewService overview, string code, Action<string> saved)
    {
        try
        {
            if (overview.SaveAfterRun(code))
                UiThread.Post(() => saved(code));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Serilog.Log.ForContext("Module", "projects").Error(ex, "Program {Code}: zapis wskaźników po przebiegu nie powiódł się", code);
        }
    }

    /// <summary>Raport do Excela z ekranu webowego programu: okno zapisu pliku (wątek okna), zapis w tle .</summary>
    private static ProjectActionResult ExportReport(ProjectService service, FileDialogs dialogs, string code, string report)
    {
        var cas = report == "casCosts";
        var path = UiThread.Invoke(() =>
            dialogs.SaveExcel(cas ? "Raport kosztów CES" : "Raport kosztów programu", cas ? $"{code}_koszty_CES.xlsx" : $"{code}_koszty.xlsx"));
        if (path is null)
            return new ProjectActionResult(false, "Anulowano – raport nie został zapisany.");
        if (!cas)
            return new ProjectActionResult(true, $"Zapisano – {service.ExportCostReport(path, code)} wierszy (Project definition × Cost Element).", path);
        var (rows, notes) = service.ExportCasCostReport(path, code);
        return new ProjectActionResult(true, $"Zapisano – {rows} wierszy (Project definition × Cost Element)"
            + (notes > 0 ? $"; uwagi: {notes} (arkusz „Uwagi” – brak grupy narzutowej albo wskaźnika)." : "."), path);
    }
}
