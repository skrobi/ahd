using PzlEv.Modules.Runs.Data;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Runs.Services;

/// <summary>Kontrakt IRunPanels: szczegóły przebiegu zakładki Przebieg ekranu programu (RunDetailsApi).</summary>
public sealed class RunPanels(IRunStore store, RunLauncher launcher, Func<ICamReview?>? cams = null) : IRunPanels
{
    public void Register(BridgeRouter router, Func<string, string, string?> saveExcel, Func<Func<Task<string?>>, Task<string?>> onUi) =>
        new RunDetailsApi(RunDetailsData.From(store, launcher.Log, launcher.IsRunning,
            (project, pinId, comment) => onUi(() => launcher.Reopen(project, pinId, comment)), () => cams?.Invoke()), saveExcel).Register(router);
}
