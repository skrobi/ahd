using PzlEv.Modules.Runs.Data;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Runs.Services;

/// <summary>Kontrakt IAcwpChanges – mostek ekranu webowego „Zmiany ACWP” (AcwpChangesApi).</summary>
public sealed class AcwpChangesLauncher(IRunStore store, Func<IProjectProcessSource?> processes) : IAcwpChanges
{
    public void Register(BridgeRouter router, Func<string, string, string?> saveExcel) =>
        new AcwpChangesApi(AcwpData.From(store, processes), saveExcel).Register(router);
}
