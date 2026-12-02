using System.Collections.ObjectModel;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Process;

namespace PzlEv.Modules.Projects.ViewModels;

/// <summary>Ekran programu – zakładka Wskaźniki: status danych (ACTUALS struktury, RABIT, produkcja, waluta), wskaźniki, odczyt kosztów ACTUALS.</summary>
public sealed partial class ProjectDetailViewModel
{
    /// <summary>Z kiedy są dane RABIT (ACTUALS) – data raportu w RABIT, import, ostatnie sprawdzenie (nagłówek).</summary>
    public string DataInfo => _actuals?.Summary ?? "Dane RABIT: wczytywanie…";

    public string DataInfoDetails => _actuals?.Details ?? "";

    /// <summary>Skąd są koszty struktury: zatwierdzony przebieg (stan danych z przypięcia) albo ostatni import – niezatwierdzone.</summary>
    public string StructureDataInfo => _costs is null ? "ACTUALS struktury: wczytywanie…" : ApprovedActuals.Summary(_approved);

    public string StructureDataDetails => ApprovedActuals.Details(_approved);

    /// <summary>Koszty struktury z ostatniego importu (brak zatwierdzonego przebiegu) – tag ostrzegawczy.</summary>
    public bool StructureDataUnapproved => _costs is not null && _approved is null;

    /// <summary>Waluta projektu w statusie (zakładka Wskaźniki): kod z danych ACTUALS i zestaw walutowy („Parametry projektu”).</summary>
    public string CurrencyInfo => ProjectIndicators.CurrencyInfo(_costsField, _currency, _currencyProblem);

    public string CurrencyDetails => ProjectIndicators.CurrencyDetails(_costsField, _currency, _currencyProblem);


    /// <summary>Dane produkcyjne (PZLPROD na żywo): chwila odczytu albo powód braku (status).</summary>
    public string ProductionInfo => ProjectIndicators.ProductionInfo(_production);

    public string ProductionDetails => ProjectIndicators.ProductionDetails(_production);

    /// <summary>Wskaźniki w grupach jak w tabeli struktury: Operational EV, Materials, Financial EV.</summary>
    public ObservableCollection<KpiGroup> Kpis { get; } = [];

    /// <summary>Daty danych ACTUALS (w tle); błąd odczytu – informacja w statusie (zakładka Wskaźniki), ekran działa dalej.</summary>
    private ActualsFreshness ReadActuals()
    {
        try
        {
            return _service.ActualsFreshness();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Daty danych ACTUALS programu {Code}", Code);
            return new ActualsFreshness([], ex.Message);
        }
    }

    /// <summary>ACWP i Actual DLH po elemencie CES, błąd odczytu kosztów, pole kwoty ACTUALS i zatwierdzony przebieg (stan danych).</summary>
    private sealed record CostData(ElementActuals Actuals, string? Error, string Field, string? Currency = null, string? CurrencyProblem = null,
        ApprovedActuals? Approved = null);

    /// <summary>
    /// ACWP po elemencie CES (w tle) z pola kwoty ACTUALS projektu i Actual DLH (Total Quantity) w stanie danych ostatniego przebiegu
    /// z zatwierdzonymi danymi ACTUALS (bez niego – ostatni import); cached – koszty w pamięci, użyte przy tym samym polu i tym samym
    /// zatwierdzonym przebiegu – jedno wywołanie procedury. Brak danych lub procedury – pusta lista i powód (struktura bez kosztów);
    /// brak pola godzin w parserze – kolumna Actual DLH pusta.
    /// </summary>
    private CostData ReadCosts(StepTimer steps, CostData? cached)
    {
        var field = ProjectSettings.DefaultActualsAmount;
        try
        {
            field = steps.Time("pole kwoty ACTUALS", () => _service.ActualsAmount(Code));
            var approved = steps.Time("zatwierdzony przebieg (ACTUALS)", ReadApproved);
            if (cached is { } c && c.Field == field && c.Approved == approved)
                return c;
            var actuals = steps.Time("koszty ACWP i godziny Actual DLH (ACTUALS)", () => _service.CostsAndHoursByElement(Code, field, approved?.AsOf));
            var (currency, problem) = steps.Time("waluta programu (ACTUALS)", () => _service.ProjectCurrency(Code, field));
            return new CostData(actuals, null, field, currency, problem, approved);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Koszty programu {Code}", Code);
            return new CostData(ElementActuals.Empty, $"koszty (ACWP) niedostępne: {ex.Message}", field);
        }
    }

    /// <summary>Zatwierdzony przebieg; błąd odczytu – null (koszty z ostatniego importu, tag „niezatwierdzone”).</summary>
    private ApprovedActuals? ReadApproved()
    {
        try
        {
            return _service.ApprovedActuals(Code);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Zatwierdzony przebieg programu {Code}", Code);
            return null;
        }
    }

    private void ShowKpis(StructureSummary summary)
    {
        Kpis.Clear();
        foreach (var group in ProjectIndicators.Kpis(summary, _costsError, _currency, _costsField, _approved, ProjectProcess.AcwpDescription(_currency)))
            Kpis.Add(group);
    }
}
