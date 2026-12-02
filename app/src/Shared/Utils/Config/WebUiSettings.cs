namespace PzlEv.Shared.Utils.Config;

/// <summary>
/// Ekrany webowe (React w WebView2, docs/architektura.md, rozdz. 5.4) – sekcja "WebUi" w pzl-ev.json, opcjonalna.
/// LegacyScreens – klucze modułów, które mimo nowego ekranu pokazują dotychczasowy ekran WPF (wycofanie ekranu bez
/// nowej wersji aplikacji). DevServerUrl – tylko dla programisty: ekrany z serwera Vite (npm run dev) zamiast zasobów
/// w exe. DevTools – narzędzia programisty (F12) i menu kontekstowe w ekranach webowych.
/// </summary>
public sealed record WebUiSettings(IReadOnlyList<string> LegacyScreens, string? DevServerUrl = null, bool DevTools = false)
{
    public static WebUiSettings Default { get; } = new([]);

    /// <summary>Moduł ma pokazać dotychczasowy ekran WPF zamiast ekranu webowego.</summary>
    public bool UsesLegacy(string moduleKey) => LegacyScreens.Contains(moduleKey, StringComparer.OrdinalIgnoreCase);
}
