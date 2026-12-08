using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Dictionaries;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Struktura programu dla ekranów webowych (zakładki Wskaźniki i Struktura – jedna sesja na program, StructureApi.Session) –
/// odczyty: nakładka, struktura P1S, „WP i CAM”, „Harmonogram i budżet”, koszty ACTUALS (stan zatwierdzonego przebiegu albo
/// ostatni import), produkcja PZLPROD, stawki i kursy, estymacje CAM. Koszty i produkcja zapamiętane do Refresh(refreshData: true)
/// – po zapisie komórek przebudowa struktury czyta tylko nakładkę i słowniki. Struktura P1S (LOG.WBS) – raz na sesję aplikacji
/// (ProjectService.Mapping), ponownie tylko na „Odśwież” (refreshP1s). Koszty ACTUALS (baza PZL_EV) czytane równolegle z odczytami
/// PZLPROD. Błąd kosztów – opis, struktura bez kosztów. Jedna przebudowa naraz (wywołania zakładek przychodzą równolegle).
/// </summary>
public sealed class StructureSession(ProjectService service, string code)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    private CostInputs? _costs;
    private ProductionData? _production;
    private P1sInputs? _mapping;
    private readonly object _sync = new();
    private volatile bool _stale;

    /// <summary>Koszty projektu w pamięci: pole kwoty, zatwierdzony przebieg, koszty po elemencie, waluta, błąd odczytu.</summary>
    public sealed record CostInputs(string Field, ApprovedActuals? Approved, ElementActuals Costs, string? Currency, string? CurrencyProblem, string? Error)
    {
        /// <summary>Nowe elementy PSP z ACTUALS (spoza struktury) – propozycje edycji struktury.</summary>
        public NewElementsData NewElements { get; init; } = NewElementsData.Empty;
    }

    public string Code { get; } = code;

    public P1sInputs Mapping => _mapping ??= service.Mapping();

    public CostInputs Costs => _costs ?? CostInputs0();

    public ProductionData? Production => _production;

    /// <summary>Czas odczytu kosztów i produkcji ostatnio zbudowanej struktury („Stan z …” przeglądu programu).</summary>
    public DateTimeOffset LoadedAt { get; private set; }

    /// <summary>Dane programu zmienione poza ekranem (zakończony przebieg) – następny Load czyta koszty i produkcję od nowa.</summary>
    public void MarkStale()
    {
        lock (_sync)
            _stale = true;
    }

    /// <summary>Ostatnio zbudowana struktura (zapis komórek szuka w niej wierszy).</summary>
    public ProjectStructure? Structure { get; private set; }

    public IReadOnlyList<LookupOption> Persons { get; private set; } = [];

    public IReadOnlyList<LookupOption> Categories { get; private set; } = [];

    public IReadOnlyList<LookupOption> Mpks { get; private set; } = [];

    public PoTree Tree { get; private set; } = new();

    /// <summary>
    /// Struktura do pokazania: wczytana wcześniej (przejście między zakładkami, powrót na ekran programu) albo – przy pierwszym
    /// odczycie i na „Odśwież” (refresh) – zbudowana od nowa; refresh czyta ponownie także strukturę P1S z PZLPROD.
    /// </summary>
    public ProjectStructure Load(bool refresh, StepTimer? steps = null)
    {
        lock (_sync)
            return Structure is { } loaded && !refresh && !_stale ? loaded : Refresh(refreshData: true, steps: steps, refreshP1s: refresh);
    }

    /// <summary>
    /// Struktura dla modułu CAM (CamWorkPackagesSource): koszty ACTUALS i produkcja PZLPROD z pamięci sesji – wspólne z ekranem programu,
    /// czytane tylko przy pierwszym odczycie, po oznaczeniu sesji jako nieaktualnej albo na refresh („Odśwież” na ekranie CAM);
    /// nakładka i słowniki programu („WP i CAM”, „Harmonogram i budżet”) – zawsze bieżące. Struktura P1S – zapamiętana na sesję aplikacji.
    /// </summary>
    /// <returns>Struktura, waluta programu i stawki ETC, braki danych (produkcja, koszty, kurs – jak ProjectService.StructureOf) albo null.</returns>
    public (ProjectStructure Structure, EtcRates Rates, string? Note) Current(bool refresh = false)
    {
        lock (_sync)
        {
            var structure = Build(refreshData: refresh || Structure is null || _stale, refreshProduction: false, steps: new StepTimer(), refreshP1s: false);
            var rates = _rates!;   // Build ustawia stawki zawsze
            var notes = new[] { _production?.Error, _costs?.Error, rates.Problem }.OfType<string>().ToList();
            return (structure, rates, notes.Count == 0 ? null : string.Join("; ", notes));
        }
    }

    private EtcRates? _rates;

    /// <summary>
    /// Koszty i produkcja programu już w pamięci (struktura zbudowana, sesja aktualna) – lista zadań CAM bierze je od razu; bez blokady
    /// (trwający odczyt innego wątku nie wstrzymuje szybkiej listy).
    /// </summary>
    public bool HasData => Structure is not null && !_stale;

    /// <summary>
    /// Buduje strukturę: refreshData – ponowny odczyt kosztów i produkcji (otwarcie, „Odśwież”, import źródeł); inaczej – z pamięci
    /// (po zapisie komórek); refreshProduction – tylko produkcja (zmiana Legacy WBS); refreshP1s – ponowny odczyt struktury P1S
    /// z PZLPROD (inaczej – zapamiętana na sesję aplikacji).
    /// </summary>
    public ProjectStructure Refresh(bool refreshData, bool refreshProduction = false, StepTimer? steps = null, bool refreshP1s = false)
    {
        lock (_sync)
            return Build(refreshData, refreshProduction, steps ?? new StepTimer(), refreshP1s);
    }

    private ProjectStructure Build(bool refreshData, bool refreshProduction, StepTimer steps, bool refreshP1s)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (refreshData)
        {
            _costs = null;
            _production = null;
            _stale = false;
            LoadedAt = DateTimeOffset.Now;
        }
        // Koszty ACTUALS (PZL_EV, zwykle najdłuższy odczyt) – w tle, równolegle z P1S i produkcją (PZLPROD).
        var costsTask = _costs is null ? Task.Run(() => steps.Time("koszty ACTUALS", ReadCosts)) : null;
        if (refreshData)
            _mapping = steps.Time("struktura P1S", () => service.Mapping(refresh: refreshP1s));
        var tree = Tree = steps.Time("nakładka Performance Objectives", () => service.Objectives(Code));
        var wpCam = steps.Time("WP i CAM", () => service.Rows(ProjectDictionaries.WpCam, Code));
        var schedule = steps.Time("Harmonogram i budżet", () => service.Rows(ProjectDictionaries.ScheduleBudget, Code));
        var categories = steps.Time("Kategorie WBS", () => service.Rows(ProjectDictionaries.WbsCategories, Code));
        if (_production is null || refreshProduction)
            _production = steps.Time("produkcja PZLPROD", () => service.Production(tree, Mapping));
        var costs = _costs ??= costsTask!.GetAwaiter().GetResult();
        var departmentRates = steps.Time("stawki wydziałów", service.DepartmentRates);
        var rates = _rates = ProjectService.EtcRatesOf(departmentRates, service.FxRates(), costs.Currency, costs.CurrencyProblem, today);
        var structure = steps.Time("budowa struktury", () => ProjectService.Structure(tree, Mapping, wpCam, schedule, costs.Costs.Amounts, _production,
            costs.Costs.Hours, costs.Costs.Labor, costs.Costs.Material, rates, costs.Costs.MaterialOverhead));
        var persons = Persons.Count > 0 && !refreshData ? null : steps.Time("osoby", service.PersonLookups);
        if (persons is not null)
            _personLookups = persons;
        Persons = ProjectService.PersonOptions(_personLookups, wpCam);
        if (steps.Time("estymacje CAM", () => service.CamEstimates(Code, today)) is { } cam)
        {
            var names = Persons.GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.OrdinalIgnoreCase);
            structure = ProjectService.WithCamEstimates(structure, cam.Cycle, cam.Saved, today, cam.Closed, c => names.GetValueOrDefault(c, c));
        }
        Categories = ProjectService.CategoryOptions(ProjectService.CategoryLookups(categories), wpCam);
        Mpks = GlobalDictionaries.LookupOptions(GlobalDictionaries.DepartmentRates, departmentRates);
        Logger.Information("Program {Code}: struktura (ekran webowy) {Steps}", Code, steps.Summary);
        return Structure = structure;
    }

    private IReadOnlyList<LookupOption> _personLookups = [];

    private CostInputs CostInputs0()
    {
        lock (_sync)
            return _costs ??= ReadCosts();
    }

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
            var news = NewElementsData.Empty;
            try
            {
                news = service.NewElements(Code, field, approved?.AsOf);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Warning(ex, "Nowe elementy PSP programu {Code}", Code);
            }
            return new CostInputs(field, approved, costs, currency, problem, null) { NewElements = news };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Koszty programu {Code}", Code);
            return new CostInputs(field, null, ElementActuals.Empty, null, null, $"koszty (ACWP) niedostępne: {ex.Message}");
        }
    }
}
