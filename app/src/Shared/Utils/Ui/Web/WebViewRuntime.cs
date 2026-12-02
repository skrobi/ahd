using System.IO;
using Microsoft.Web.WebView2.Core;
using Serilog;

namespace PzlEv.Shared.Utils.Ui.Web;

/// <summary>
/// Wspólne środowisko WebView2 dla wszystkich ekranów webowych (jeden proces przeglądarki). Dane przeglądarki
/// (pamięć podręczna) – %LOCALAPPDATA%\PZL-EV\WebView2, nie obok exe: exe bywa uruchamiany z dysku sieciowego tylko
/// do odczytu. Wymaga Microsoft Edge WebView2 Runtime (Evergreen – w Windows 10/11 instalowany przez Windows Update).
/// </summary>
public static class WebViewRuntime
{
    private static Task<CoreWebView2Environment>? _environment;

    public static string UserDataFolder { get; } =
        Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "PZL-EV", "WebView2");

    /// <summary>Wersja zainstalowanego WebView2 Runtime; null – brak (ekran webowy pokaże komunikat).</summary>
    public static string? Version()
    {
        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Środowisko – tworzone raz (przy pierwszym ekranie webowym); błąd – ponowna próba przy następnym.</summary>
    public static Task<CoreWebView2Environment> Environment()
    {
        var task = _environment;
        if (task is null || task.IsFaulted || task.IsCanceled)
            _environment = task = Create();
        return task;
    }

    private static async Task<CoreWebView2Environment> Create()
    {
        Directory.CreateDirectory(UserDataFolder);
        var options = new CoreWebView2EnvironmentOptions { Language = "pl-PL" };
        var environment = await CoreWebView2Environment.CreateAsync(null, UserDataFolder, options);
        Log.Information("WebView2 Runtime {Version}, dane {Folder}", environment.BrowserVersionString, UserDataFolder);
        return environment;
    }
}
