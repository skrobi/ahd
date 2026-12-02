using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka ekranów webowych modułu Programy (docs/architektura.md, rozdz. 5.4). Lista – jak ProjectListViewModel:
/// Projects.GetList (programy z ostatnim przebiegiem), Projects.Delete (ProjectService.Delete), Projects.New (kreator WPF).
/// Ekran programu (zakładki Wskaźniki, Raporty, Foldery): Projects.GetOverview (ProjectOverviewService), Projects.ExportReport
/// (raporty Excel – okno zapisu pliku), Projects.CreateFolders; pozostałe zakładki – Projects.OpenClassic (ekran programu WPF
/// na wskazanej zakładce). Zakończony przebieg programu – zdarzenie Projects.RunFinished.
/// </summary>
public sealed class ProjectsApi(
    Func<IReadOnlyList<ProjectListEntry>> list,
    Func<string, string?> delete,
    Func<string, ProjectOverview?> overview,
    Func<string, string, ProjectActionResult> exportReport,
    Func<string, ProjectActionResult> createFolders,
    Func<string, int, Task> openClassic,
    Func<Task> newProject,
    Action<Action<string>>? onRunFinished = null)
{
    /// <summary>Zakładki ekranu programu WPF otwierane z ekranu webowego → indeks (kolejność w ProjectDetailView.xaml).</summary>
    public static IReadOnlyDictionary<string, int> ClassicTabs { get; } = new Dictionary<string, int>
    {
        ["structure"] = 1,
        ["dictionaries"] = 3,
        ["configuration"] = 4,
        ["run"] = 5,
    };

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
        router.Register<ProjectCodeRequest, ProjectOverview>("Projects.GetOverview", (request, _) =>
            Task.FromResult(overview(Code(request.Code)) ?? throw new BridgeException("NotFound", $"Nie ma programu {request.Code}.")));
        router.Register<ProjectReportRequest, ProjectActionResult>("Projects.ExportReport", (request, _) =>
            Task.FromResult(Reports.Contains(request.Report)
                ? exportReport(Code(request.Code), request.Report)
                : throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznany raport '{request.Report}'")));
        router.Register<ProjectCodeRequest, ProjectActionResult>("Projects.CreateFolders", (request, _) => Task.FromResult(createFolders(Code(request.Code))));
        router.Register<ProjectTabRequest, bool>("Projects.OpenClassic", async (request, _) =>
        {
            if (!ClassicTabs.TryGetValue(request.Tab ?? "", out var tab))
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznana zakładka '{request.Tab}'");
            await openClassic(Code(request.Code), tab);
            return true;
        });
        router.Register("Projects.New", async _ =>
        {
            await newProject();
            return true;
        });
        onRunFinished?.Invoke(code => router.Publish("Projects.RunFinished", new ProjectCodeRequest(code)));
    }

    /// <summary>Wiersz listy z programu, jego ostatniego przebiegu (null – brak) i folderu.</summary>
    public static ProjectListEntry Entry(ProjectInfo project, RunPinRow? run, string folder) => new(
        project.Code, project.Name, project.Type, ProjectTypes.Label(project.Type), folder,
        run is null ? null : new ProjectRunView(run.Label, run.Status, run.StartedAt, run.FinishedAt, run.Errors, run.Warnings, run.Summary,
            run.Status == RunStatuses.Running));

    private static string Code(string? code) =>
        string.IsNullOrWhiteSpace(code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : code.Trim();
}
