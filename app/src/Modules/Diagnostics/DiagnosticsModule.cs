using PzlEv.Modules.Diagnostics.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Diagnostics;

/// <summary>
/// Diagnostyka środowiska: wynik testu stosu (runtime, pakiety, ścieżka, konto), migracje bazy i PZLPROD. Ekran webowy (trasa
/// „diagnostics”).
/// </summary>
public sealed class DiagnosticsModule : IModule
{
    public string Key => ModuleKeys.Diagnostics;

    public string? NavLabel => "Diagnostyka";

    public string Doc => "app/README.md";

    public string? Route => "diagnostics";

    public void RegisterScreen(BridgeRouter router, ModuleContext context) =>
        new DiagnosticsApi(EnvironmentDiagnostics.From(context.Services)).Register(router);
}
