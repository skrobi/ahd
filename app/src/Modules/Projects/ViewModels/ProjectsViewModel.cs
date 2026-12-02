using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Dialogs;
using PzlEv.Shared.Utils.Ui.Mvvm;
using Serilog;

namespace PzlEv.Modules.Projects.ViewModels;

/// <summary>
/// Moduł Projekty – jedna strona naraz: lista, kreator projektu albo ekran projektu. Operacje w tle – Busy. webList – lista
/// jako ekran webowy (strona ProjectListWebPage; kreator i ekran programu – WPF).
/// </summary>
public sealed class ProjectsViewModel : ObservableObject
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    private readonly ProjectService _service;
    private readonly IFileDialogs _dialogs;
    private readonly INavigator? _navigator;
    private readonly bool _webList;
    private object _page = null!;

    public ProjectsViewModel(ProjectService service, IFileDialogs dialogs, INavigator? navigator = null, bool webList = false)
    {
        _service = service;
        _dialogs = dialogs;
        _navigator = navigator;
        _webList = webList;
        ShowList();
    }

    /// <summary>Operacja w tle wspólna dla stron modułu (pasek „Trwa: …”).</summary>
    public BusyState Busy { get; } = new();

    /// <summary>Bieżąca strona; poprzednia jest zwalniana (odpięcie od zdarzeń przebiegów – bez wycieku pamięci).</summary>
    public object Page
    {
        get => _page;
        private set
        {
            var previous = _page;
            if (SetProperty(ref _page, value) && !ReferenceEquals(previous, value))
                (previous as IDisposable)?.Dispose();
        }
    }

    public void ShowList() => Page = _webList
        ? ProjectListWebPage.Instance
        : new ProjectListViewModel(_service, _dialogs, Busy, ShowWizard, code => _ = ShowProject(code));

    public void ShowWizard() => Page = new WizardViewModel(_service, _dialogs, Busy, ShowList, code => _ = ShowProject(code));

    /// <summary>Ekran programu WPF; tab – zakładka (indeks w ProjectDetailView.xaml), null – pierwsza.</summary>
    public async Task ShowProject(string code, int? tab = null)
    {
        try
        {
            if (await Busy.Run($"Otwieranie programu {code}…", () => _service.Find(code)) is { } project)
            {
                var detail = new ProjectDetailViewModel(_service, _dialogs, Busy, project, ShowList,
                    _navigator is null ? null : link => _navigator.NavigateTo(ModuleKeys.MasterData, link));
                if (_webList)
                    detail.BackLabel = $"← Program {code}";   // powrót – ekran webowy programu (tam lista)
                if (tab is { } index)
                    detail.SelectedTab = index;
                Page = detail;
                return;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Otwarcie programu {Code}", code);
        }
        ShowList();
    }
}
