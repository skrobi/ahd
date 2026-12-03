using PzlEv.Modules.Cam.Services;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui.Mvvm;

namespace PzlEv.Modules.Cam.ViewModels;

/// <summary>
/// Wyniki EV CAM-a (tasks/F11.5) – tylko odczyt: WP ze wszystkich programów w jednej walucie, zakres razem / robocizna / materiały,
/// sumy z wskaźnikami liczonymi z sum, odchylenia według progów (CamResults).
/// </summary>
public sealed class CamResultsViewModel : ObservableObject
{
    private IReadOnlyList<CamWorkPackage> _wps = [];
    private CamScope _scope = CamScope.All;
    private CamCurrency _currency = CamCurrency.Pln;
    private bool _currencyChosen;

    public IReadOnlyList<CamResultRow> Rows { get; private set; } = [];

    public IReadOnlyList<SummaryTile> Tiles { get; private set; } = [];

    public IReadOnlyList<CamDeviation> Deviations { get; private set; } = [];

    public string Note { get; private set; } = "";

    public bool ScopeAll { get => _scope == CamScope.All; set { if (value) SetScope(CamScope.All); } }

    public bool ScopeLabor { get => _scope == CamScope.Labor; set { if (value) SetScope(CamScope.Labor); } }

    public bool ScopeMaterial { get => _scope == CamScope.Material; set { if (value) SetScope(CamScope.Material); } }

    public bool CurrencyProgram { get => _currency == CamCurrency.Program; set { if (value) SetCurrency(CamCurrency.Program); } }

    public bool CurrencyPln { get => _currency == CamCurrency.Pln; set { if (value) SetCurrency(CamCurrency.Pln); } }

    public bool CurrencyUsd { get => _currency == CamCurrency.Usd; set { if (value) SetCurrency(CamCurrency.Usd); } }

    public bool CanUseProgramCurrency => CamResults.SingleCurrency(_wps);

    public void Load(IReadOnlyList<CamWorkPackage> wps)
    {
        _wps = wps;
        // Domyślnie waluta programu (gdy wspólna); waluta wybrana przez użytkownika zostaje przy odświeżeniu i zmianie CAM-a.
        _currency = CamScreen.Currency(wps, _currencyChosen ? _currency : null);
        Recalculate();
    }

    private void SetScope(CamScope scope)
    {
        _scope = scope;
        Recalculate();
    }

    private void SetCurrency(CamCurrency currency)
    {
        _currencyChosen = true;
        _currency = CamScreen.Currency(_wps, currency);
        Recalculate();
    }

    private void Recalculate()
    {
        var results = CamScreen.Results(_wps, _scope, _currency);
        (Rows, Tiles, Deviations, Note) = (results.Rows, results.Tiles, results.Deviations, results.Note);
        OnPropertyChanged(string.Empty);
    }
}
