using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Services;
using PzlEv.Modules.Runs.Views;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Runs.ViewModels;

/// <summary>Kontrakt IRunPanels: panel przebiegu programu (RunPanelView z RunPanelViewModel) i szczegóły przebiegu ekranu webowego (RunDetailsApi).</summary>
public sealed class RunPanels(IRunStore store, RunLauncher launcher, Func<IAcwpChanges?> acwpChanges, Func<ICamReview?>? cams = null) : IRunPanels
{
    public IRunPanel Create(string project) =>
        new Panel(new RunPanelViewModel(store, launcher, acwpChanges(), project, new PzlEv.Shared.Utils.Ui.Dialogs.FileDialogs(), cams));

    public void Register(BridgeRouter router, Func<string, string, string?> saveExcel, Func<Func<Task<string?>>, Task<string?>> onUi) =>
        new RunDetailsApi(RunDetailsData.From(store, launcher.Log, launcher.IsRunning,
            (project, pinId, comment) => onUi(() => launcher.Reopen(project, pinId, comment)), () => cams?.Invoke()), saveExcel).Register(router);

    private sealed class Panel(RunPanelViewModel model) : IRunPanel
    {
        public object View { get; } = new RunPanelView { DataContext = model };

        public event Action<DictionaryLink>? FixRequested
        {
            add => model.FixRequested += value;
            remove => model.FixRequested -= value;
        }

        public void Dispose() => model.Dispose();
    }
}
