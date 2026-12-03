using System.Windows;
using PzlEv.Modules.Diagnostics.Services;
using PzlEv.Modules.Diagnostics.ViewModels;
using PzlEv.Modules.Diagnostics.Views;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;

namespace PzlEv.Modules.Diagnostics;

/// <summary>
/// Diagnostyka środowiska: wynik testu stosu (runtime, pakiety, ścieżka, konto), migracje bazy i PZLPROD. Ekran webowy (trasa
/// „diagnostics”); pzl-ev.json WebUi.LegacyScreens = [ "diagnostics" ] – dotychczasowy ekran WPF.
/// </summary>
public sealed class DiagnosticsModule : IModule
{
    public string Key => ModuleKeys.Diagnostics;

    public string? NavLabel => "Diagnostyka";

    public string Doc => "app/README.md";

    public FrameworkElement CreateView(ModuleContext context)
    {
        if (context.Services.Config.Web.UsesLegacy(Key))
            return new DiagnosticsView { DataContext = new DiagnosticsViewModel(context.Services) };
        return WebScreen.Create(context, Key, "diagnostics", new DiagnosticsApi(EnvironmentDiagnostics.From(context.Services)).Register);
    }
}
