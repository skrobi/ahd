using System.Text.Json;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Models.PzlProd;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Przegląd programu dla ekranu webowego (Projects.GetOverview) – bez budowy struktury: ostatni przebieg i jego etap, wskaźniki
/// zapisane po ostatnim zakończonym uruchomieniu przebiegu (RUN_Indicators, migracja 066), raporty i foldery.
/// Zapis wskaźników (SaveAfterRun) – po zakończeniu uruchomienia przebiegu, w tle: struktura z sesji programu wspólnej z zakładką
/// Struktura (StructureSession, odczyt kosztów i produkcji od nowa) → podsumowanie struktury, wskaźniki (ProjectIndicators)
/// i statusy danych. Błąd kosztów, produkcji albo dat ACTUALS – opis w statusie, zapis działa dalej.
/// </summary>
public sealed class ProjectOverviewService(ProjectService service, Func<string, StructureSession> sessions)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    public ProjectOverview? Read(string code)
    {
        if (service.Find(code) is not { } project)
            return null;
        var steps = new Shared.Utils.Data.StepTimer();
        var runs = service.Runs;
        var lastRun = steps.Time("ostatni przebieg", () => Safe(() => runs?.Latest().GetValueOrDefault(code), "ostatni przebieg"));
        var stage = lastRun is null || runs is null ? null : steps.Time("etap przebiegu", () => Safe(() => Stage(runs.Steps(lastRun.PinId)), "etap przebiegu"));
        var saved = steps.Time("zapisane wskaźniki", () => Safe(() => service.LastIndicators(code), "zapisane wskaźniki"));
        var process = service.Process(code, project.Type, null);
        var folderCheck = service.Folders.CheckStructure(code);
        Logger.Information("Program {Code}: przegląd (ekran webowy) {Steps}", code, steps.Summary);

        return new ProjectOverview(
            project.Code, project.Name, project.Type, ProjectTypes.Label(project.Type), project.RecordedAt, project.RecordedBy,
            lastRun is null ? null : ProjectsApi.Entry(project, lastRun, "").LastRun,
            stage,
            View(saved, lastRun),
            process.HasBurdenReport,
            new ProjectFoldersView(service.Folders.PathOf(code), service.Folders.Preview(code), Level(folderCheck.Level), folderCheck.Message, service.Folders.ItRequest(code)),
            DateTimeOffset.Now);
    }

    /// <summary>Uruchomienie zakończone (także z ostrzeżeniami albo z zaakceptowanymi błędami) – jego wskaźniki są zapisywane.</summary>
    public static bool IsFinished(string status) => status is RunStatuses.Ok or RunStatuses.Warnings or RunStatuses.Errors;

    /// <summary>
    /// Po zakończeniu pracy przebiegu programu (zdarzenie IRunLauncher.Finished, w tle): najnowsze uruchomienie zakończone – liczy
    /// wskaźniki ze struktury programu (koszty i produkcja czytane od nowa) i zapisuje je w RUN_Indicators. Zwraca true – zapisano.
    /// </summary>
    public bool SaveAfterRun(string code)
    {
        if (service.Find(code) is not { } project || service.Runs?.Latest().GetValueOrDefault(code) is not { } run || !IsFinished(run.Status))
            return false;
        var steps = new Shared.Utils.Data.StepTimer();
        var payload = Compute(project, run, steps);
        steps.Time("zapis wskaźników", () =>
        {
            service.SaveIndicators(code, run.PinId, JsonSerializer.Serialize(payload));
            return true;
        });
        Logger.Information("Program {Code}: wskaźniki przebiegu {Run} zapisane {Steps}", code, Name(run), steps.Summary);
        return true;
    }

    /// <summary>Wskaźniki zakładki Wskaźniki ze struktury programu w chwili zakończenia uruchomienia przebiegu.</summary>
    private IndicatorsPayload Compute(ProjectInfo project, RunPinRow run, Shared.Utils.Data.StepTimer steps)
    {
        var code = project.Code;
        var session = sessions(code);
        var structure = session.Refresh(refreshData: true, steps: steps);
        var (field, approved, _, currency, currencyProblem, costsError) = session.Costs;
        var production = session.Production!;
        var actuals = Safe(service.ActualsFreshness, "daty ACTUALS") ?? new ActualsFreshness([], "nie udało się odczytać");
        var process = service.Process(code, project.Type, null);
        var summary = structure.Summary;
        return new IndicatorsPayload(Name(run), run.Status, session.LoadedAt,
            Statuses(approved, costsError, actuals, production, field, currency, currencyProblem),
            ProjectIndicators.Kpis(summary, costsError, currency, field, approved, process.AcwpDescription(currency)),
            new ProjectStructureStats(summary.Wps, summary.Cams, summary.ElementsWithoutWp, summary.WpsWithoutBudget, summary.Start, summary.Finish));
    }

    /// <summary>
    /// Zapisane wskaźniki do pokazania; Note – najnowsze uruchomienie (lastRun) jest inne niż to z zapisem (trwa albo nie zakończyło się):
    /// wskaźniki z ostatniego zakończonego. null – brak zapisu albo zapis nieczytelny.
    /// </summary>
    public static ProjectIndicatorsView? View(SavedIndicators? saved, RunPinRow? lastRun)
    {
        if (saved is null)
            return null;
        IndicatorsPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<IndicatorsPayload>(saved.Payload);
        }
        catch (JsonException ex)
        {
            Logger.Warning(ex, "Zapisane wskaźniki uruchomienia {PinId} nieczytelne", saved.PinId);
            return null;
        }
        if (payload is null)
            return null;
        var note = lastRun is null || lastRun.PinId == saved.PinId ? null
            : lastRun.Status == RunStatuses.Running || !IsFinished(lastRun.Status)
                ? $"Przebieg {Name(lastRun)} jeszcze się nie zakończył – wskaźniki z ostatniego zakończonego przebiegu {payload.RunLabel}."
                : $"Wskaźniki z przebiegu {payload.RunLabel} – zapis po przebiegu {Name(lastRun)} nie powiódł się albo jeszcze trwa.";
        return new ProjectIndicatorsView(saved.PinId, payload.RunLabel, payload.RunStatus, payload.DataAt, saved.SavedAt, saved.SavedBy,
            payload.Statuses, payload.Kpis, payload.Structure, note);
    }

    /// <summary>Etap najnowszego uruchomienia prostymi słowami (jak asystent zakładki Przebieg); null – uruchomienie bez etapów.</summary>
    public static string? Stage(IReadOnlyList<RunStepRow> steps)
    {
        if (steps.Count == 0)
            return null;
        var done = steps.Count(s => s.Status == RunStepStatuses.Done);
        var at = steps.FirstOrDefault(s => s.Status == RunStepStatuses.Running) ?? steps.FirstOrDefault(s => s.Status != RunStepStatuses.Done);
        if (at is null)
            return $"Wszystkie etapy zakończone ({done} z {steps.Count}).";
        var what = at.Status switch
        {
            RunStepStatuses.Running => "w toku",
            RunStepStatuses.NeedsAction => "czeka na decyzję",
            RunStepStatuses.Failed => "zatrzymany – błąd",
            RunStepStatuses.Stale => "nieaktualny – do ponownego wykonania",
            _ => "do wykonania",
        };
        return $"Etap {at.StepNo} z {steps.Count} „{at.Name}” – {what}. Zrobione {done} z {steps.Count}.";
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

    private static string Name(RunPinRow run) => $"{run.Code} #{run.PinNo}";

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
