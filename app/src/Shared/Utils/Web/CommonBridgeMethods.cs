using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using PzlEv.Shared.Utils.Data;
using Serilog;
using Serilog.Events;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Metody mostka dostępne na każdym ekranie webowym: App.GetInfo (kontekst aplikacji), App.Log (log z ekranu),
/// Shell.Navigate (przejście do ekranu innego modułu – starego WPF albo nowego, po kluczu z ModuleKeys),
/// App.GetSettings / App.SaveSetting (ustawienia widoku użytkownika – tylko w zakresie tego ekranu).
/// </summary>
public static partial class CommonBridgeMethods
{
    /// <summary>Najdłuższy wpis logu z ekranu – dłuższy jest obcinany (ekran nie może zapełnić logu).</summary>
    public const int MaxLogLength = 4000;

    /// <summary>Największa wartość ustawienia (JSON) i liczba ustawień ekranu – ustawienia widoku, nie dane.</summary>
    public const int MaxSettingLength = 4000;

    public const int MaxSettings = 50;

    public static void Register(BridgeRouter router, AppServices services, string webViewVersion, Action<string> navigate, IUserSettings? settings = null)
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

        if (settings is null)
            return;
        router.Register("App.GetSettings", _ => Task.FromResult(settings.Read(router.Screen)));
        router.Register<SaveSettingRequest, bool>("App.SaveSetting", (request, _) =>
        {
            if (string.IsNullOrEmpty(request.Key) || !SettingKey().IsMatch(request.Key))
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Niepoprawny klucz ustawienia '{request.Key}'");
            if (request.Value.ValueKind == JsonValueKind.Undefined)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Brak wartości ustawienia {request.Key}");
            if (request.Value.GetRawText().Length > MaxSettingLength)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Ustawienie {request.Key} jest za duże");
            var current = settings.Read(router.Screen);
            if (!current.ContainsKey(request.Key) && current.Count >= MaxSettings)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Za dużo ustawień ekranu {router.Screen}");
            try
            {
                settings.Write(router.Screen, request.Key, request.Value);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Warning(ex, "Web {Screen}: ustawienie {Key} nie zapisane", router.Screen, request.Key);
                throw new BridgeException("SettingsUnavailable", "Nie udało się zapamiętać ustawienia widoku (plik ustawień niedostępny).");
            }
            return Task.FromResult(true);
        });
    }

    private static string Clip(string? text) =>
        text is null ? "" : text.Length <= MaxLogLength ? text : text[..MaxLogLength] + "…";

    [GeneratedRegex("^[a-z][a-z0-9-]{1,40}$")]
    private static partial Regex ModuleKey();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9._-]{0,63}$")]
    private static partial Regex SettingKey();
}
