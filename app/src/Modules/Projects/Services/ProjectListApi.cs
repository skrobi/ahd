using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka listy Programy (ekran webowy, docs/architektura.md, rozdz. 5.4) – dane i akcje jak ProjectListViewModel:
/// Projects.GetList (programy z ostatnim przebiegiem), Projects.Delete (trwałe usunięcie – ProjectService.Delete),
/// Projects.Open / Projects.New – przejście do ekranu programu / kreatora (dotychczasowe ekrany WPF modułu).
/// Zakończony przebieg programu – zdarzenie Projects.RunFinished (lista odświeża stan).
/// </summary>
public sealed class ProjectListApi(
    Func<IReadOnlyList<ProjectListEntry>> list,
    Func<string, string?> delete,
    Func<string, Task> open,
    Func<Task> newProject,
    Action<Action<string>>? onRunFinished = null)
{
    public void Register(BridgeRouter router)
    {
        router.Register("Projects.GetList", _ => Task.FromResult(list()));
        router.Register<ProjectCodeRequest, bool>("Projects.Delete", (request, _) =>
        {
            if (delete(Code(request)) is { } refused)
                throw new BridgeException("Refused", refused);
            return Task.FromResult(true);
        });
        router.Register<ProjectCodeRequest, bool>("Projects.Open", async (request, _) =>
        {
            await open(Code(request));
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

    private static string Code(ProjectCodeRequest request) =>
        string.IsNullOrWhiteSpace(request.Code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : request.Code.Trim();
}
