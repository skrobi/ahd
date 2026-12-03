using System.Windows;
using System.Windows.Controls;
using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Modules.Projects.ViewModels;
using PzlEv.Modules.Projects.Views;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Ui.Dialogs;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;

namespace PzlEv.Modules.Projects;

/// <summary>Projekty (F01, F02): lista, kreator projektu z nakładką Performance Objectives i słownikami projektu, ekran projektu z gotowością.</summary>
public sealed class ProjectsModule : IModule
{
    private ProjectService? _service;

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
        services.Contracts.Register<ICamWorkPackages>(new CamWorkPackagesSource(_service));
        services.Contracts.Register<ICostAssignment>(new CostAssignmentSource(_service));
    }

    /// <summary>
    /// Lista programów i ekran programu (zakładki Wskaźniki, Struktura, Raporty, Słowniki programu, Konfiguracja, Przebieg, Foldery)
    /// – ekran webowy (React, trasy „projects”, „projects/&lt;kod&gt;”); kreator i ekran programu WPF („Klasyczny ekran”) – dotychczasowe
    /// strony WPF w tym samym miejscu (ProjectsViewModel.Page): widoczny jest ekran webowy, gdy stroną jest lista; powrót ze
    /// strony WPF – ekran webowy w miejscu, z którego ją otwarto. pzl-ev.json WebUi.LegacyScreens = [ "projects" ] – całość WPF.
    /// </summary>
    public FrameworkElement CreateView(ModuleContext context)
    {
        var service = _service!;
        if (context.Services.Config.Web.UsesLegacy(Key))
            return new ProjectsView { DataContext = new ProjectsViewModel(service, new FileDialogs(), context.Navigator) };

        var pages = new ProjectsViewModel(service, new FileDialogs(), context.Navigator, webList: true);
        var wpf = new ProjectsView { DataContext = pages };
        var dialogs = new FileDialogs();
        var overview = new ProjectOverviewService(service);
        var api = new ProjectsApi(
            () =>
            {
                var runs = service.Runs?.Latest() ?? new Dictionary<string, RunPinRow>();
                return service.Projects().Select(p => ProjectsApi.Entry(p, runs.GetValueOrDefault(p.Code), service.Folders.PathOf(p.Code))).ToList();
            },
            service.Delete,
            code => overview.Read(code, DateOnly.FromDateTime(DateTime.Today)),
            (code, report) => ExportReport(service, dialogs, code, report),
            code =>
            {
                var created = service.Folders.Create(code);
                return new ProjectActionResult(true, created.Count == 0 ? "Wszystkie foldery programu istnieją." : $"Utworzono foldery: {string.Join(", ", created)}.");
            },
            (code, tab) => Application.Current.Dispatcher.InvokeAsync(() => pages.ShowProject(code, tab)).Task.Unwrap(),
            () => Application.Current.Dispatcher.InvokeAsync(pages.ShowWizard).Task,
            handler =>
            {
                if (service.Runs is { } runs)
                    runs.Finished += handler;
            });
        var dispatcher = Application.Current.Dispatcher;
        var structure = new StructureApi(service, new StructureUi(
            (title, file) => dispatcher.Invoke(() => dialogs.SaveExcel(title, file)),
            title => dispatcher.Invoke(() => dialogs.OpenExcel(title)),
            import => dispatcher.InvokeAsync(import.SignIn).Task.Unwrap()));
        var objectives = new ObjectivesApi(service.Objectives, () => service.Mapping().Describe, service.ValidateObjectives, (code, tree) =>
        {
            var saved = service.SaveObjectives(code, tree);
            if (saved.Result?.Success == true)
                structure.Invalidate(code);
            return saved;
        });
        // Kreator programu (/projects/new).
        var wizard = new WizardApi(service, (title, file) => dispatcher.Invoke(() => dialogs.SaveExcel(title, file)), title => dispatcher.Invoke(() => dialogs.OpenExcel(title)));
        var run = new RunApi(() => service.Runs, start => dispatcher.InvokeAsync(start).Task.Unwrap());
        // Zakładki „Słowniki programu” i „Konfiguracja”: tabela słownika (DictionaryApi), po zapisie – przebudowa tabeli struktury.
        var dictionaryScope = new ProjectDictionaryScope(service, (code, _) => structure.Invalidate(code));
        var dictionaries = new DictionaryApi(dictionaryScope, new DictionaryUi(
            (title, file) => dispatcher.Invoke(() => dialogs.SaveExcel(title, file)),
            title => dispatcher.Invoke(() => dialogs.OpenExcel(title))));
        var web = (WebScreenHost)WebScreen.Create(context, Key, "projects", router =>
        {
            api.Register(router);
            run.Register(router);
            structure.Register(router);
            structure.RegisterFiles(router);
            objectives.Register(router);
            wizard.Register(router);
            dictionaries.Register(router);
            dictionaryScope.Register(router);
            // „Zmiany ACWP” (/projects/<kod>/acwp) – mostek modułu Przebiegi.
            service.AcwpChanges?.Register(router, (title, file) => dispatcher.Invoke(() => dialogs.SaveExcel(title, file)));
            // Szczegóły przebiegu zakładki Przebieg (Runs.*) – mostek modułu Przebiegi.
            service.RunPanels?.Register(router, (title, file) => dispatcher.Invoke(() => dialogs.SaveExcel(title, file)), start => dispatcher.InvokeAsync(start).Task.Unwrap());
        });
        var host = new Grid { Children = { web, wpf } };

        void Show()
        {
            var list = pages.Page is ProjectListWebPage;
            web.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
            wpf.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
            if (list)
                web.NotifyActivated();
        }

        pages.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProjectsViewModel.Page))
                Show();
        };
        Show();
        return host;
    }

    /// <summary>Raport do Excela z ekranu webowego programu: okno zapisu pliku (wątek okna), zapis w tle – jak zakładka Raporty WPF.</summary>
    private static ProjectActionResult ExportReport(ProjectService service, FileDialogs dialogs, string code, string report)
    {
        var cas = report == "casCosts";
        var path = Application.Current.Dispatcher.Invoke(() =>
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
