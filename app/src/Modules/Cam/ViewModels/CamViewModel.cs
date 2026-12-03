using System.Collections.ObjectModel;
using System.Windows.Input;
using PzlEv.Modules.Cam.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui.Mvvm;
using Serilog;

namespace PzlEv.Modules.Cam.ViewModels;

/// <summary>
/// Ekran modułu CAM (docs/funkcjonalnosc.md; tasks/F11.3–F11.5): Estymacje – lista zadań cyklu i formularz WP (wprowadzanie dla
/// Finansów); Postęp estymacji – monitoring finansisty: wymagane WP wobec zatwierdzonych po programach i CAM-ach (decyzje – etap przebiegu
/// „Estymacje CAM”); Wyniki EV – przegląd tylko do odczytu. Test – bez uprawnień (wybór CAM-a z listy).
/// </summary>
public sealed class CamViewModel : ObservableObject
{
    private static readonly ILogger Logger = Log.ForContext("Module", "cam");

    private readonly CamService _service;
    private IReadOnlyList<CamPerson> _cams = [];
    private CamPerson? _selectedCam;
    private IReadOnlyList<CamWorkPackage> _wps = [];
    private CamCycle? _cycle;
    private CamCycle? _weekly;
    private bool _onlyToDo = true;
    private EstimateEditorViewModel? _editor;
    private string _status = "";
    private int _selectedTab;

    public CamViewModel(CamService service)
    {
        _service = service;
        Refresh = new AsyncRelayCommand(() => LoadCam(), () => !Busy.IsBusy && _selectedCam is not null);
        Open = new RelayCommand(p => _ = OpenRow(p as CamWorkRow));
        // Powrót z formularza: tylko estymacje cyklu z bazy (WP i struktury programów bez zmian) – pełny odczyt: „Odśwież”.
        Back = new RelayCommand(_ => { Editor = null; _ = LoadWorklist(); });
        RefreshProgress = new AsyncRelayCommand(LoadProgress, () => !Busy.IsBusy);
        _ = Load();
    }

    public BusyState Busy { get; } = new();

    public ICommand Refresh { get; }

    public ICommand Open { get; }

    public ICommand Back { get; }

    public ICommand RefreshProgress { get; }

    public IReadOnlyList<CamPerson> Cams { get => _cams; private set => SetProperty(ref _cams, value); }

    public CamPerson? SelectedCam
    {
        get => _selectedCam;
        set
        {
            if (SetProperty(ref _selectedCam, value) && value is not null)
            {
                Editor = null;
                _ = LoadCam();
            }
        }
    }

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value) && value == 1)
                if (_progressCycle != _cycle?.Period)
                    _ = LoadProgress();   // raz na cykl – dalej „Odśwież” (struktury wszystkich programów)
        }
    }

    public string CycleText => CamScreen.CycleText(_cycle, _weekly);

    public string ProgressText { get; private set; } = "";

    public ObservableCollection<CamWorkRow> Rows { get; } = [];

    private List<CamWorkRow> _allRows = [];

    public bool OnlyToDo
    {
        get => _onlyToDo;
        set { if (SetProperty(ref _onlyToDo, value)) ShowRows(); }
    }

    public EstimateEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (SetProperty(ref _editor, value))
            {
                OnPropertyChanged(nameof(IsEditing));
                OnPropertyChanged(nameof(IsListing));
            }
        }
    }

    public bool IsEditing => _editor is not null;

    public bool IsListing => _editor is null;

    /// <summary>Postęp estymacji cyklu po programach i po CAM-ach (wymagane WP – z CAM-em, niezakończone).</summary>
    public IReadOnlyList<CamProgressRow> ProgressByProgram { get; private set; } = [];

    public IReadOnlyList<CamProgressRow> ProgressByCam { get; private set; } = [];

    public string ProgressSummary { get; private set; } = "";

    public CamResultsViewModel Results { get; } = new();

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    private async Task Load()
    {
        if (!_service.Available)
        {
            Status = "Moduł Projekty niedostępny – brak danych WP.";
            return;
        }
        await Try(async () =>
        {
            var (cams, cycle) = await Busy.Run("Wczytywanie CAM-ów…", () => (_service.Cams(), _service.Cycle()));
            _cycle = cycle;
            OnPropertyChanged(nameof(CycleText));
            Cams = cams;
            if (cams.Count == 0)
                Status = "Brak CAM-ów – przypisz CAM do WP w strukturze programu („WP i CAM”).";
            SelectedCam = cams.FirstOrDefault();
        });
    }

    private string? _progressCycle;

    /// <summary>Lista zadań z bieżących estymacji cyklu dla wczytanych WP CAM-a (bez odczytu struktur programów).</summary>
    private async Task LoadWorklist()
    {
        if (_selectedCam is not { } cam || _cycle is not { } cycle)
            return;
        await Try(async () =>
        {
            var wps = _wps;
            var weekly = _weekly;
            var items = await Busy.Run("Estymacje cyklu…", () => _service.Worklist(wps, cycle, weekly));
            if (ReferenceEquals(_selectedCam, cam))
                ShowWorklist(items);
        });
    }

    private void ShowWorklist(IReadOnlyList<CamWorkItem> items)
    {
        _allRows = items.Select(CamScreen.Row).ToList();
        ProgressText = CamScreen.ProgressText(items);
        OnPropertyChanged(nameof(ProgressText));
        ShowRows();
    }

    private async Task LoadCam()
    {
        if (_selectedCam is not { } cam)
            return;
        await Try(async () =>
        {
            var (wps, cycle, weekly) = await Busy.Run($"Wczytywanie WP – {cam.Label} (struktury programów)…", () =>
            {
                var packages = _service.WorkPackages(cam.Code);
                return (packages, _service.Cycle(), packages.Any(w => w.WeeklyCycle) ? _service.Cycle(true) : null);
            });
            // W międzyczasie wybrano innego CAM-a – wynik tego odczytu nieaktualny (pokazuje go odczyt nowego CAM-a).
            if (!ReferenceEquals(_selectedCam, cam))
                return;
            _wps = wps;
            _cycle = cycle;
            _weekly = weekly;
            OnPropertyChanged(nameof(CycleText));
            var items = await Busy.Run("Estymacje cyklu…", () => _service.Worklist(wps, cycle, weekly));
            if (!ReferenceEquals(_selectedCam, cam))
                return;
            ShowWorklist(items);
            Results.Load(wps);
            Status = CamScreen.LoadStatus(cam, wps);
        });
    }

    private void ShowRows()
    {
        Rows.Clear();
        foreach (var row in _allRows.Where(r => !_onlyToDo || r.ToDo))
            Rows.Add(row);
    }

    private async Task OpenRow(CamWorkRow? row)
    {
        if (row is null)
            return;
        await Try(async () =>
        {
            var (history, last) = await Busy.Run("Historia estymacji…", () => (_service.History(row.Item.Estimate), _service.LastApproved(row.Item.Estimate)));
            Editor = new EstimateEditorViewModel(row.Item.Wp, row.Item.Estimate, history, last, Save);
        });
    }

    private async Task Save(EstimateEditorViewModel editor, bool submit)
    {
        await Try(async () =>
        {
            var outcome = await Busy.Run(submit ? "Wysyłanie estymacji…" : "Zapis szkicu…", () => _service.Save(editor.Wp, editor.Current(), submit));
            editor.Message = outcome.Message;
            if (outcome.Ok && outcome.Estimate is { } saved)
                editor.Saved(saved);
        });
    }

    /// <summary>Postęp estymacji cyklu we wszystkich programach (struktura każdego programu z CAM-ami – CamService.Progress).</summary>
    private async Task LoadProgress()
    {
        await Try(async () =>
        {
            var cycle = _cycle ?? await Busy.Run("Cykl…", () => _service.Cycle());
            var review = await Busy.Run("Postęp estymacji – struktury programów…", () => _service.Progress(cycle));
            _progressCycle = cycle.Period;
            var progress = CamScreen.Progress(review, cycle, _cams, DateOnly.FromDateTime(DateTime.Today));
            (ProgressByProgram, ProgressByCam, ProgressSummary) = (progress.ByProgram, progress.ByCam, progress.Summary);
            OnPropertyChanged(nameof(ProgressByProgram));
            OnPropertyChanged(nameof(ProgressByCam));
            OnPropertyChanged(nameof(ProgressSummary));
        });
    }

    private async Task Try(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Moduł CAM");
            Status = $"Błąd: {ex.Message}";
        }
    }
}
