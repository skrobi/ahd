using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Models.PzlProd;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Przegląd programu dla ekranu webowego (Projects.GetOverview) – te same odczyty co ekran WPF przy otwarciu programu
/// (ProjectDetailViewModel.Reload): nakładka, struktura P1S, słowniki WP i CAM / Harmonogram i budżet, koszty ACTUALS
/// (stan zatwierdzonego przebiegu albo ostatni import), produkcja PZLPROD, stawki i kursy → podsumowanie struktury i wskaźniki
/// (ProjectIndicators). Błąd kosztów, produkcji albo dat ACTUALS – opis w statusie, przegląd działa dalej (jak ekran WPF).
/// </summary>
public sealed class ProjectOverviewService(ProjectService service)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    public ProjectOverview? Read(string code, DateOnly today)
    {
        if (service.Find(code) is not { } project)
            return null;
        var steps = new Shared.Utils.Data.StepTimer();
        var tree = steps.Time("nakładka Performance Objectives", () => service.Objectives(code));
        var mapping = steps.Time("struktura P1S", () => service.Mapping());
        var wpCam = steps.Time("WP i CAM", () => service.Rows(ProjectDictionaries.WpCam, code));
        var schedule = steps.Time("Harmonogram i budżet", () => service.Rows(ProjectDictionaries.ScheduleBudget, code));

        var field = Shared.Models.Dictionaries.ProjectSettings.DefaultActualsAmount;
        ApprovedActuals? approved = null;
        ElementActuals costs = ElementActuals.Empty;
        string? costsError = null, currency = null, currencyProblem = null;
        try
        {
            field = steps.Time("pole kwoty ACTUALS", () => service.ActualsAmount(code));
            approved = Safe(() => service.ApprovedActuals(code), "zatwierdzony przebieg");
            costs = steps.Time("koszty ACTUALS", () => service.CostsAndHoursByElement(code, field, approved?.AsOf));
            (currency, currencyProblem) = steps.Time("waluta", () => service.ProjectCurrency(code, field));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Koszty programu {Code}", code);
            costsError = $"koszty (ACWP) niedostępne: {ex.Message}";
        }
        var production = steps.Time("produkcja PZLPROD", () => service.Production(tree, mapping));
        var rates = ProjectService.EtcRatesOf(service.DepartmentRates(), service.FxRates(), currency, currencyProblem, today);
        var structure = steps.Time("budowa struktury", () =>
            ProjectService.Structure(tree, mapping, wpCam, schedule, costs.Amounts, production, costs.Hours, costs.Labor, costs.Material, rates));
        var actuals = Safe(service.ActualsFreshness, "daty ACTUALS") ?? new ActualsFreshness([], "nie udało się odczytać");
        var lastRun = Safe(() => service.Runs?.Latest().GetValueOrDefault(code), "ostatni przebieg");
        var process = service.Process(code, project.Type, null);
        var folderCheck = service.Folders.CheckStructure(code);
        Logger.Information("Program {Code}: przegląd (ekran webowy) {Steps}", code, steps.Summary);

        var summary = structure.Summary;
        return new ProjectOverview(
            project.Code, project.Name, project.Type, ProjectTypes.Label(project.Type), project.RecordedAt, project.RecordedBy,
            lastRun is null ? null : ProjectsApi.Entry(project, lastRun, "").LastRun,
            Statuses(approved, costsError, actuals, production, field, currency, currencyProblem),
            ProjectIndicators.Kpis(summary, costsError, currency, field, approved, process.AcwpDescription(currency)),
            new ProjectStructureStats(summary.Wps, summary.Cams, summary.ElementsWithoutWp, summary.WpsWithoutBudget, summary.Start, summary.Finish),
            process.HasBurdenReport,
            new ProjectFoldersView(service.Folders.PathOf(code), service.Folders.Preview(code), Level(folderCheck.Level), folderCheck.Message, service.Folders.ItRequest(code)),
            DateTimeOffset.Now);
    }

    /// <summary>Statusy danych jak w zakładce Wskaźniki ekranu WPF: ACTUALS struktury, RABIT, produkcja, waluta.</summary>
    public static IReadOnlyList<ProjectStatusChip> Statuses(ApprovedActuals? approved, string? costsError, ActualsFreshness actuals, ProductionData production,
        string field, string? currency, string? currencyProblem) =>
    [
        new("structure", costsError is null ? ApprovedActuals.Summary(approved) : "ACTUALS struktury: koszty niedostępne",
            costsError ?? ApprovedActuals.Details(approved), costsError is not null ? "error" : approved is null ? "warning" : "neutral"),
        new("rabit", actuals.Summary, actuals.Details, actuals.Error is not null || actuals.Files.Count == 0 ? "warning" : "neutral"),
        new("production", ProjectIndicators.ProductionInfo(production), ProjectIndicators.ProductionDetails(production), production.Error is null ? "neutral" : "warning"),
        new("currency", ProjectIndicators.CurrencyInfo(field, currency, currencyProblem), ProjectIndicators.CurrencyDetails(field, currency, currencyProblem),
            currencyProblem is null ? "neutral" : "warning"),
    ];

    private static string Level(CheckLevel level) => level == CheckLevel.Error ? "error" : level == CheckLevel.Warning ? "warning" : "ok";

    private static T? Safe<T>(Func<T> read, string what)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Przegląd programu – {What}", what);
            return default;
        }
    }
}
