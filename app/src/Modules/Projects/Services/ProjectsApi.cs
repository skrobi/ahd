using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka ekranów webowych modułu Programy (docs/architektura.md, rozdz. 5.4). Lista:
/// Projects.GetList (programy z ostatnim przebiegiem), Projects.Delete (ProjectService.Delete); kreator – WizardApi (/projects/new).
/// Ekran programu (zakładki Wskaźniki, Raporty, Foldery): Projects.GetOverview (ProjectOverviewService), Projects.ExportReport
/// (raporty Excel – okno zapisu pliku), Projects.CreateFolders; pozostałe zakładki – StructureApi, DictionaryApi, RunApi i Runs.*.
/// Zakończony przebieg programu – zdarzenie Projects.RunFinished; zapisane po nim wskaźniki programu – Projects.IndicatorsSaved.
/// </summary>
public sealed class ProjectsApi(
    Func<IReadOnlyList<ProjectListEntry>> list,
    Func<string, string?> delete,
    Func<string, bool, ProjectOverview?> overview,
    Func<string, string, ProjectActionResult> exportReport,
    Func<string, ProjectActionResult> createFolders,
    Action<Action<string>>? onRunFinished = null,
    Action<Action<string>>? onIndicatorsSaved = null)
{
    public static IReadOnlySet<string> Reports { get; } = new HashSet<string> { "costs", "casCosts" };

    public void Register(BridgeRouter router)
    {
        router.Register("Projects.GetList", _ => Task.FromResult(list()));
        router.Register<ProjectCodeRequest, bool>("Projects.Delete", (request, _) =>
        {
            if (delete(Code(request.Code)) is { } refused)
                throw new BridgeException("Refused", refused);
            return Task.FromResult(true);
        });
        router.Register<StructureRequest, ProjectOverview>("Projects.GetOverview", (request, _) =>
            Task.FromResult(overview(Code(request.Code), request.Refresh) ?? throw new BridgeException("NotFound", $"Nie ma programu {request.Code}.")));
        router.Register<ProjectReportRequest, ProjectActionResult>("Projects.ExportReport", (request, _) =>
            Task.FromResult(Reports.Contains(request.Report)
                ? exportReport(Code(request.Code), request.Report)
                : throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznany raport '{request.Report}'")));
        router.Register<ProjectCodeRequest, ProjectActionResult>("Projects.CreateFolders", (request, _) => Task.FromResult(createFolders(Code(request.Code))));
        onRunFinished?.Invoke(code => router.Publish("Projects.RunFinished", new ProjectCodeRequest(code)));
        onIndicatorsSaved?.Invoke(code => router.Publish("Projects.IndicatorsSaved", new ProjectCodeRequest(code)));
    }

    /// <summary>Wiersz listy z programu, jego ostatniego przebiegu (null – brak) i folderu.</summary>
    public static ProjectListEntry Entry(ProjectInfo project, RunPinRow? run, string folder) => new(
        project.Code, project.Name, project.Type, ProjectTypes.Label(project.Type), folder,
        run is null ? null : new ProjectRunView(run.Label, run.Status, run.StartedAt, run.FinishedAt, run.Errors, run.Warnings, run.Summary,
            run.Status == RunStatuses.Running));

    private static string Code(string? code) =>
        string.IsNullOrWhiteSpace(code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : code.Trim();
}
