using System.Windows;
using PzlEv.Modules.WebPreview.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;

namespace PzlEv.Modules.WebPreview;

/// <summary>
/// Podgląd nowego interfejsu (React w WebView2, docs/architektura.md, rozdz. 5.4): ekran demonstracyjny fundamentu –
/// mostek, zdarzenia, obsługa błędów, przejścia do ekranów WPF – i katalog komponentów design systemu. Bez danych
/// biznesowych. Usunięcie: linia w Shell/ModuleCatalog.cs.
/// </summary>
public sealed class WebPreviewModule : IModule
{
    public string Key => ModuleKeys.WebPreview;

    public string? NavLabel => "Nowy interfejs";

    public string Doc => "docs/architektura.md (rozdz. 5.4)";

    public FrameworkElement CreateView(ModuleContext context)
    {
        var api = new PreviewApi(TimeSpan.FromMilliseconds(400));
        return WebScreen.Create(context, Key, "preview", api.Register);
    }
}
