using System.Windows;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Shared.Utils.Ui.Web;

/// <summary>
/// Tworzenie ekranu webowego modułu (docs/architektura.md, rozdz. 5.4): moduł w CreateView podaje trasę ekranu React
/// (app/web/src/screens) i rejestruje swoje metody mostka. Metody wspólne (App.GetInfo, App.Log, Shell.Navigate)
/// i ustawienia widoku użytkownika (App.GetSettings, App.SaveSetting) – zawsze. Przykład: <c>WebScreen.Create(context, ModuleKeys.Import, "import", r =&gt; api.Register(r))</c>.
/// </summary>
public static class WebScreen
{
    public static FrameworkElement Create(ModuleContext context, string moduleKey, string route, Action<BridgeRouter> register)
    {
        var router = new BridgeRouter(moduleKey);
        CommonBridgeMethods.Register(router, context.Services, WebViewRuntime.Version() ?? "brak",
            key => Application.Current.Dispatcher.Invoke(() => context.Navigator.NavigateTo(key)),
            new FileUserSettings(FileUserSettings.DefaultPath, context.Services.User.Account));
        register(router);
        return new WebScreenHost(router, route, context.Services.Config.Web);
    }
}
