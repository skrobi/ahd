using System.Windows;
using System.Windows.Controls;
using PzlEv.Modules.Projects.Data;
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
    /// Lista programów – ekran webowy (React, trasa „projects”); kreator i ekran programu – dotychczasowe strony WPF w tym samym
    /// miejscu (ProjectsViewModel.Page): widoczny jest ekran webowy, gdy stroną jest lista. pzl-ev.json WebUi.LegacyScreens =
    /// [ "projects" ] – lista WPF.
    /// </summary>
    public FrameworkElement CreateView(ModuleContext context)
    {
        var service = _service!;
        if (context.Services.Config.Web.UsesLegacy(Key))
            return new ProjectsView { DataContext = new ProjectsViewModel(service, new FileDialogs(), context.Navigator) };

        var pages = new ProjectsViewModel(service, new FileDialogs(), context.Navigator, webList: true);
        var wpf = new ProjectsView { DataContext = pages };
        var api = new ProjectListApi(
            () =>
            {
                var runs = service.Runs?.Latest() ?? new Dictionary<string, RunPinRow>();
                return service.Projects().Select(p => ProjectListApi.Entry(p, runs.GetValueOrDefault(p.Code), service.Folders.PathOf(p.Code))).ToList();
            },
            service.Delete,
            code => Application.Current.Dispatcher.InvokeAsync(() => pages.ShowProject(code)).Task.Unwrap(),
            () => Application.Current.Dispatcher.InvokeAsync(pages.ShowWizard).Task,
            handler =>
            {
                if (service.Runs is { } runs)
                    runs.Finished += handler;
            });
        var web = (WebScreenHost)WebScreen.Create(context, Key, "projects", api.Register);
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
}
