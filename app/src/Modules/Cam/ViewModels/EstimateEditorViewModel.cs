using System.Collections.ObjectModel;
using PzlEv.Modules.Cam.Models;
using PzlEv.Modules.Cam.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Files;
using PzlEv.Shared.Utils.Ui.Mvvm;

namespace PzlEv.Modules.Cam.ViewModels;

/// <summary>Wiersz roku w formularzu (godziny albo materiały): propozycja systemu, wartość CAM (tekst – liczba po polsku), różnica, stawka i koszt.</summary>
public sealed class YearRowViewModel(EstimateEditorViewModel owner, char kind, int year, decimal? proposal, decimal value) : ObservableObject
{
    private string _valueText = PolishNumber.ToDisplay(value, kind == CamLineKinds.Hours ? 0 : 2);
    private decimal _value = value;

    public char Kind { get; } = kind;

    public int Year { get; } = year;

    public decimal? Proposal { get; } = proposal;

    /// <summary>Edycja wartości – jak formularz (po wysłaniu zablokowana).</summary>
    public bool Editable => owner.Editable;

    public void EditableChanged() => OnPropertyChanged(nameof(Editable));

    public decimal Value => _value;

    public string ProposalText => Proposal is { } p ? PolishNumber.ToDisplay(p, Kind == CamLineKinds.Hours ? 0 : 2) : "—";

    /// <summary>Wartość CAM; tekst nie-liczba albo ujemny – poprzednia wartość zostaje (komunikat w Error).</summary>
    public string ValueText
    {
        get => _valueText;
        set
        {
            if (!SetProperty(ref _valueText, value))
                return;
            Error = PolishNumber.TryParse(string.IsNullOrWhiteSpace(value) ? "0" : value, out var parsed) && parsed >= 0 ? null : "liczba ≥ 0";
            if (Error is null)
                _value = parsed;
            OnPropertyChanged(nameof(Error));
            OnPropertyChanged(nameof(DiffText));
            OnPropertyChanged(nameof(Changed));
            owner.Recalculate();
        }
    }

    public string? Error { get; private set; }

    public bool Changed => _value != (Proposal ?? 0);

    public string DiffText => Changed ? (_value - (Proposal ?? 0) > 0 ? "+" : "") + PolishNumber.ToDisplay(_value - (Proposal ?? 0), Kind == CamLineKinds.Hours ? 0 : 2) : "0";

    public string RateText { get; set; } = "";

    public bool RateFallback { get; set; }

    public string CostText { get; set; } = "";

    public void Refresh(string rate, bool fallback, string cost)
    {
        (RateText, RateFallback, CostText) = (rate, fallback, cost);
        OnPropertyChanged(nameof(RateText));
        OnPropertyChanged(nameof(RateFallback));
        OnPropertyChanged(nameof(CostText));
    }
}

/// <summary>
/// Formularz estymacji WP (docs/funkcjonalnosc.md, moduł CAM): 1 daty prognozy, 2 godziny w latach, 3 materiały w latach,
/// 4 uzasadnienie i wysyłka z podsumowaniem dla Finansów; punkt odniesienia i historia. Zapis – rodzic (CamViewModel).
/// </summary>
public sealed class EstimateEditorViewModel : ObservableObject
{
    private DateTime? _forecastStart;
    private DateTime? _forecastFinish;
    private DateTime? _actualStart;
    private DateTime? _actualFinish;
    private string _justification;
    private string _message = "";
    private string _errors = "";

    public EstimateEditorViewModel(CamWorkPackage wp, CamEstimate estimate, IReadOnlyList<CamEstimateEvent> history, CamEstimate? lastApproved,
        Func<EstimateEditorViewModel, bool, Task> save)
    {
        Wp = wp;
        Estimate = estimate;
        Editable = CamStatuses.Editable(estimate.Status);
        _forecastStart = estimate.ForecastStart?.ToDateTime(TimeOnly.MinValue);
        _forecastFinish = estimate.ForecastFinish?.ToDateTime(TimeOnly.MinValue);
        _actualStart = estimate.ActualStart?.ToDateTime(TimeOnly.MinValue);
        _actualFinish = estimate.ActualFinish?.ToDateTime(TimeOnly.MinValue);
        _justification = estimate.Justification ?? "";
        foreach (var line in estimate.Of(CamLineKinds.Hours))
            Hours.Add(new YearRowViewModel(this, CamLineKinds.Hours, line.Year, line.Proposal, line.Value));
        foreach (var line in estimate.Of(CamLineKinds.Material))
            Materials.Add(new YearRowViewModel(this, CamLineKinds.Material, line.Year, line.Proposal, line.Value));
        History = CamScreen.History(history);
        Context = CamScreen.Context(wp, lastApproved);
        // Wartość, której nie da się odczytać, zostawia w wierszu poprzednią liczbę – zapis odmówiony, żeby nie wysłać innej wartości niż widoczna.
        Task Save(bool submit)
        {
            if (!HasInvalidValues)
                return save(this, submit);
            Message = "Nie zapisano – popraw wartości oznaczone w tabeli.";
            return Task.CompletedTask;
        }
        SaveDraft = new AsyncRelayCommand(() => Save(false), () => Editable);
        Submit = new AsyncRelayCommand(() => Save(true), () => Editable);
        Recalculate();
    }

    public CamWorkPackage Wp { get; }

    public CamEstimate Estimate { get; private set; }

    public bool Editable { get; private set; }

    public string Title => Wp.Name;

    public string Subtitle => CamScreen.Subtitle(Wp);

    public string Status => Estimate.Status;

    public string? ReviewNote => Estimate.Status == CamStatuses.Returned ? Estimate.ReviewNote : null;

    public bool HasReviewNote => ReviewNote is not null;

    public string HoursSource => CamScreen.HoursSource(Wp);

    public string MaterialSource => CamScreen.MaterialSource(Wp);

    public ObservableCollection<YearRowViewModel> Hours { get; } = [];

    public ObservableCollection<YearRowViewModel> Materials { get; } = [];

    public IReadOnlyList<SummaryTile> Context { get; }

    public IReadOnlyList<string> History { get; }

    public ObservableCollection<SummaryTile> Summary { get; } = [];

    /// <summary>Rzeczywisty start WP podany przez CAM-a; puste – w strukturze zostaje obecna data (wpisana albo z produkcji).</summary>
    public DateTime? ActualStart
    {
        get => _actualStart;
        set { if (SetProperty(ref _actualStart, value)) Recalculate(); }
    }

    /// <summary>Rzeczywisty koniec WP podany przez CAM-a; puste – bez zmiany w strukturze.</summary>
    public DateTime? ActualFinish
    {
        get => _actualFinish;
        set { if (SetProperty(ref _actualFinish, value)) Recalculate(); }
    }

    /// <summary>Daty rzeczywiste w strukturze programu (podpowiedź przy pustych polach).</summary>
    public string ActualNote => CamScreen.ActualNote(Wp);

    public DateTime? ForecastStart
    {
        get => _forecastStart;
        set { if (SetProperty(ref _forecastStart, value)) Recalculate(); }
    }

    /// <summary>Prognozowany koniec; koniec w późniejszym roku niż ostatni wiersz – dochodzą wiersze lat do roku końca (bez propozycji, 0).</summary>
    public DateTime? ForecastFinish
    {
        get => _forecastFinish;
        set
        {
            if (!SetProperty(ref _forecastFinish, value))
                return;
            if (value is { } finish)
            {
                AddYears(Hours, CamLineKinds.Hours, finish.Year);
                AddYears(Materials, CamLineKinds.Material, finish.Year);
            }
            Recalculate();
        }
    }

    /// <summary>W wierszu roku jest wartość, której nie da się odczytać jako liczby ≥ 0.</summary>
    public bool HasInvalidValues => Hours.Concat(Materials).Any(r => r.Error is not null);

    private void AddYears(ObservableCollection<YearRowViewModel> rows, char kind, int lastYear)
    {
        for (var year = rows.Count == 0 ? lastYear : rows[^1].Year + 1; year <= lastYear; year++)
            rows.Add(new YearRowViewModel(this, kind, year, null, 0));
    }

    public string FinishNote { get; private set; } = "";

    public bool FinishShifted { get; private set; }

    public string Justification
    {
        get => _justification;
        set { if (SetProperty(ref _justification, value)) Recalculate(); }
    }

    public string JustificationLabel { get; private set; } = "";

    public string Errors { get => _errors; private set => SetProperty(ref _errors, value); }

    public string Message { get => _message; set => SetProperty(ref _message, value); }

    public System.Windows.Input.ICommand SaveDraft { get; }

    public System.Windows.Input.ICommand Submit { get; }

    /// <summary>Estymacja z wartości formularza (do zapisu i wyliczeń).</summary>
    public CamEstimate Current() => Estimate with
    {
        ForecastStart = _forecastStart is { } s ? DateOnly.FromDateTime(s) : null,
        ForecastFinish = _forecastFinish is { } f ? DateOnly.FromDateTime(f) : null,
        ActualStart = _actualStart is { } a ? DateOnly.FromDateTime(a) : null,
        ActualFinish = _actualFinish is { } b ? DateOnly.FromDateTime(b) : null,
        Justification = string.IsNullOrWhiteSpace(_justification) ? null : _justification.Trim(),
        Lines = [.. Hours.Select(r => new CamEstimateLine(r.Kind, r.Year, r.Proposal, r.Value)), .. Materials.Select(r => new CamEstimateLine(r.Kind, r.Year, r.Proposal, r.Value))],
    };

    /// <summary>Po zapisie: estymacja z bazy (status, wersja), blokada edycji po wysłaniu.</summary>
    public void Saved(CamEstimate estimate)
    {
        Estimate = estimate;
        Editable = CamStatuses.Editable(estimate.Status);
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Editable));
        foreach (var row in Hours.Concat(Materials))
            row.EditableChanged();
        OnPropertyChanged(nameof(ReviewNote));
        OnPropertyChanged(nameof(HasReviewNote));
        Recalculate();
    }

    public void Recalculate()
    {
        if (Summary is null)
            return;   // wywołanie z konstruktora wierszy
        var calc = CamScreen.Calculate(Wp, Current(), HasInvalidValues);
        foreach (var row in Hours)
            if (calc.HourCosts.FirstOrDefault(c => c.Year == row.Year) is { } cost)
                row.Refresh(cost.Rate, cost.Fallback, cost.Cost);
        Summary.Clear();
        foreach (var tile in calc.Summary)
            Summary.Add(tile);
        (FinishShifted, FinishNote, JustificationLabel, Errors) = (calc.FinishShifted, calc.FinishNote, calc.JustificationLabel, calc.Errors);
        OnPropertyChanged(nameof(FinishNote));
        OnPropertyChanged(nameof(FinishShifted));
        OnPropertyChanged(nameof(JustificationLabel));
    }

}
