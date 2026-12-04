using PzlEv.Modules.WebPreview.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.WebPreview;

/// <summary>
/// Podgląd nowego interfejsu (React w WebView2, docs/architektura.md, rozdz. 5.4): ekran demonstracyjny fundamentu –
/// mostek, zdarzenia, obsługa błędów, przejścia do ekranów innych modułów – i katalog komponentów design systemu. Bez danych
/// biznesowych. Bez pozycji w menu (ekran pod adresem #/preview). Usunięcie: linia w Shell/ModuleCatalog.cs.
/// </summary>
public sealed class WebPreviewModule : IModule
{
    public string Key => ModuleKeys.WebPreview;

    public string? NavLabel => null;

    public string Doc => "docs/architektura.md (rozdz. 5.4)";

    public string? Route => "preview";

    public void RegisterScreen(BridgeRouter router, ModuleContext context) => new PreviewApi(TimeSpan.FromMilliseconds(400)).Register(router);
}
