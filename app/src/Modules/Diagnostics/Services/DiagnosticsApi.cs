using PzlEv.Modules.Diagnostics.Models;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Diagnostics.Services;

/// <summary>
/// Metody mostka ekranu webowego Diagnostyka: Diagnostics.Get (środowisko, pakiety, migracje, PZLPROD), Diagnostics.Migrate
/// (druga migracja w toku – Refused), Diagnostics.CheckPzlProd – logika w EnvironmentDiagnostics.
/// </summary>
public sealed class DiagnosticsApi(EnvironmentDiagnostics diagnostics)
{
    public void Register(BridgeRouter router)
    {
        router.Register("Diagnostics.Get", ct => Task.Run(() => diagnostics.Overview(), ct));
        router.Register("Diagnostics.Migrate", ct => Task.Run(() =>
            diagnostics.Migrate() ?? throw new BridgeException("Refused", "Migracja już trwa – poczekaj na jej wynik."), ct));
        router.Register("Diagnostics.CheckPzlProd", ct => Task.Run(() => diagnostics.CheckPzlProd(), ct));
    }
}
