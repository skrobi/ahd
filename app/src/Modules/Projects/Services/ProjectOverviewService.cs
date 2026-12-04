using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Models.PzlProd;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Przegląd programu dla ekranu webowego (Projects.GetOverview) – struktura z sesji programu wspólnej z zakładką Struktura
/// (StructureSession: wczytana wcześniej albo, przy pierwszym odczycie i na „Odśwież”, budowana od nowa) → podsumowanie
/// struktury i wskaźniki (ProjectIndicators). Błąd kosztów, produkcji albo dat ACTUALS – opis w statusie, przegląd działa dalej.
/// </summary>
public sealed class ProjectOverviewService(ProjectService service, Func<string, StructureSession> sessions)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    public ProjectOverview? Read(string code, DateOnly today, bool refresh = false)
    {
        if (service.Find(code) is not { } project)
            return null;
        var steps = new Shared.Utils.Data.StepTimer();
        var session = sessions(project.Code);
        var structure = session.Load(refresh, steps);
        var (field, approved, _, currency, currencyProblem, costsError) = session.Costs;
        var production = session.Production!;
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
            session.LoadedAt);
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
