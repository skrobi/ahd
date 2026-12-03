namespace PzlEv.Shared.Utils.Config;

/// <summary>
/// Ekrany webowe (React w WebView2, docs/architektura.md, rozdz. 5.4) – sekcja "WebUi" w pzl-ev.json, opcjonalna.
/// DevServerUrl – tylko dla programisty: ekrany z serwera Vite (npm run dev) zamiast zasobów w exe. DevTools – narzędzia
/// programisty (F12) i menu kontekstowe w oknie aplikacji.
/// </summary>
public sealed record WebUiSettings(string? DevServerUrl = null, bool DevTools = false)
{
    public static WebUiSettings Default { get; } = new();
}
