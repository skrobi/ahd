using System.Text.RegularExpressions;
using PzlEv.Shared.Utils.Data;
using Serilog;
using Serilog.Events;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Metody mostka dostępne na każdym ekranie webowym: App.GetInfo (kontekst aplikacji), App.Log (log z ekranu),
/// Shell.Navigate (przejście do ekranu innego modułu – starego WPF albo nowego, po kluczu z ModuleKeys).
/// </summary>
public static partial class CommonBridgeMethods
{
    /// <summary>Najdłuższy wpis logu z ekranu – dłuższy jest obcinany (ekran nie może zapełnić logu).</summary>
    public const int MaxLogLength = 4000;

    public static void Register(BridgeRouter router, AppServices services, string webViewVersion, Action<string> navigate)
    {
        var log = Log.ForContext("Module", router.Screen).ForContext("Web", router.Screen);

        router.Register("App.GetInfo", _ => Task.FromResult(new AppInfo(
            services.AppVersion, services.Config.Environment, services.User.Account, services.DataDescription, router.Screen, webViewVersion)));

        router.Register<WebLogEntry, bool>("App.Log", (entry, _) =>
        {
            var level = entry.Level?.ToLowerInvariant() switch
            {
                "error" => LogEventLevel.Error,
                "warning" or "warn" => LogEventLevel.Warning,
                _ => LogEventLevel.Information,
            };
            log.Write(level, "Web {Screen}: {Message} {Detail}", router.Screen, Clip(entry.Message), Clip(entry.Detail));
            return Task.FromResult(true);
        });

        router.Register<NavigateRequest, bool>("Shell.Navigate", (request, _) =>
        {
            if (string.IsNullOrWhiteSpace(request.ModuleKey) || !ModuleKey().IsMatch(request.ModuleKey))
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Niepoprawny klucz modułu '{request.ModuleKey}'");
            navigate(request.ModuleKey);
            return Task.FromResult(true);
        });
    }

    private static string Clip(string? text) =>
        text is null ? "" : text.Length <= MaxLogLength ? text : text[..MaxLogLength] + "…";

    [GeneratedRegex("^[a-z][a-z0-9-]{1,40}$")]
    private static partial Regex ModuleKey();
}
