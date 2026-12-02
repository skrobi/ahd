using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Dictionaries;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Struktura programu dla ekranów webowych – te same odczyty co ekran WPF (ProjectDetailViewModel.Reload): nakładka,
/// struktura P1S, „WP i CAM”, „Harmonogram i budżet”, koszty ACTUALS (stan zatwierdzonego przebiegu albo ostatni import),
/// produkcja PZLPROD, stawki i kursy, estymacje CAM. Koszty i produkcja zapamiętane do Refresh(refreshData: true) – po zapisie
/// komórek przebudowa struktury czyta tylko nakładkę i słowniki (jak ekran WPF). Błąd kosztów – opis, struktura bez kosztów.
/// </summary>
public sealed class StructureSession(ProjectService service, string code)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    private CostInputs? _costs;
    private ProductionData? _production;
    private P1sInputs? _mapping;

    /// <summary>Koszty projektu w pamięci: pole kwoty, zatwierdzony przebieg, koszty po elemencie, waluta, błąd odczytu.</summary>
    public sealed record CostInputs(string Field, ApprovedActuals? Approved, ElementActuals Costs, string? Currency, string? CurrencyProblem, string? Error);

    public string Code { get; } = code;

    public P1sInputs Mapping => _mapping ??= service.Mapping();

    public CostInputs Costs => _costs ?? CostInputs0();

    public ProductionData? Production => _production;

    /// <summary>Ostatnio zbudowana struktura (zapis komórek szuka w niej wierszy).</summary>
    public ProjectStructure? Structure { get; private set; }

    public IReadOnlyList<LookupOption> Persons { get; private set; } = [];

    public IReadOnlyList<LookupOption> Categories { get; private set; } = [];

    public IReadOnlyList<LookupOption> Mpks { get; private set; } = [];

    public PoTree Tree { get; private set; } = new();

    /// <summary>
    /// Buduje strukturę: refreshData – ponowny odczyt P1S, kosztów i produkcji (otwarcie, „Odśwież”); inaczej – z pamięci
    /// (po zapisie komórek); refreshProduction – tylko produkcja (zmiana Legacy WBS).
    /// </summary>
    public ProjectStructure Refresh(bool refreshData, bool refreshProduction = false, StepTimer? steps = null)
    {
        steps ??= new StepTimer();
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (refreshData)
        {
            _mapping = steps.Time("struktura P1S", () => service.Mapping(refresh: true));
            _costs = null;
            _production = null;
        }
        var tree = Tree = steps.Time("nakładka Performance Objectives", () => service.Objectives(Code));
        var wpCam = steps.Time("WP i CAM", () => service.Rows(ProjectDictionaries.WpCam, Code));
        var schedule = steps.Time("Harmonogram i budżet", () => service.Rows(ProjectDictionaries.ScheduleBudget, Code));
        var categories = steps.Time("Kategorie WBS", () => service.Rows(ProjectDictionaries.WbsCategories, Code));
        var costs = _costs ??= steps.Time("koszty ACTUALS", ReadCosts);
        if (_production is null || refreshProduction)
            _production = steps.Time("produkcja PZLPROD", () => service.Production(tree, Mapping));
        var departmentRates = steps.Time("stawki wydziałów", service.DepartmentRates);
        var rates = ProjectService.EtcRatesOf(departmentRates, service.FxRates(), costs.Currency, costs.CurrencyProblem, today);
        var structure = steps.Time("budowa struktury", () => ProjectService.Structure(tree, Mapping, wpCam, schedule, costs.Costs.Amounts, _production,
            costs.Costs.Hours, costs.Costs.Labor, costs.Costs.Material, rates));
        if (steps.Time("estymacje CAM", () => service.CamEstimates(Code, today)) is { } cam)
            structure = ProjectService.WithCamEstimates(structure, cam.Cycle, cam.Saved, today);
        var persons = Persons.Count > 0 && !refreshData ? null : steps.Time("osoby", service.PersonLookups);
        if (persons is not null)
            _personLookups = persons;
        Persons = ProjectService.PersonOptions(_personLookups, wpCam);
        Categories = ProjectService.CategoryOptions(ProjectService.CategoryLookups(categories), wpCam);
        Mpks = GlobalDictionaries.LookupOptions(GlobalDictionaries.DepartmentRates, departmentRates);
        Logger.Information("Program {Code}: struktura (ekran webowy) {Steps}", Code, steps.Summary);
        return Structure = structure;
    }

    private IReadOnlyList<LookupOption> _personLookups = [];

    private CostInputs CostInputs0() => _costs ??= ReadCosts();

    private CostInputs ReadCosts()
    {
        var field = ProjectSettings.DefaultActualsAmount;
        try
        {
            field = service.ActualsAmount(Code);
            ApprovedActuals? approved = null;
            try
            {
                approved = service.ApprovedActuals(Code);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Warning(ex, "Zatwierdzony przebieg programu {Code}", Code);
            }
            var costs = service.CostsAndHoursByElement(Code, field, approved?.AsOf);
            var (currency, problem) = service.ProjectCurrency(Code, field);
            return new CostInputs(field, approved, costs, currency, problem, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Koszty programu {Code}", Code);
            return new CostInputs(field, null, ElementActuals.Empty, null, null, $"koszty (ACWP) niedostępne: {ex.Message}");
        }
    }
}
