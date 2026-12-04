using System.IO;
using System.Reflection;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Zasoby ekranów webowych (app/web/dist – index.html, JS, CSS) wbudowane w PZL-EV.exe (EmbeddedResource
/// „PzlEv.Web.&lt;ścieżka&gt;”, src/PzlEv.csproj). WebView2 pobiera je z wirtualnego adresu https://pzl-ev.example/ –
/// host podaje treść z pamięci; bez lokalnego serwera HTTP i bez plików obok exe (docs/architektura.md, rozdz. 5.4).
/// Dostęp tylko do zasobów z listy – ścieżka spoza niej (np. „..”) = brak zasobu.
/// </summary>
public sealed class WebAssets
{
    public const string ResourcePrefix = "PzlEv.Web.";

    private readonly Assembly _assembly;
    private readonly Dictionary<string, string> _resources;

    public WebAssets(Assembly assembly)
    {
        _assembly = assembly;
        // Nazwa zasobu: PzlEv.Web.assets\index-abc.js (Windows) albo PzlEv.Web.assets/index-abc.js – klucz z „/”.
        _resources = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .ToDictionary(n => Normalize(n[ResourcePrefix.Length..]) ?? n, n => n, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Zbudowany frontend jest w exe (jest index.html).</summary>
    public bool Available => _resources.ContainsKey("index.html");

    public int Count => _resources.Count;

    /// <summary>Otwiera zasób dla ścieżki adresu (np. „/assets/index-abc.js”); null – brak zasobu.</summary>
    public Stream? Open(string urlPath, out string contentType)
    {
        contentType = ContentType(urlPath);
        var key = Normalize(urlPath);
        if (key is null || !_resources.TryGetValue(key, out var name))
            return null;
        return _assembly.GetManifestResourceStream(name);
    }

    /// <summary>
    /// Ścieżka adresu → klucz zasobu: bez zapytania i „#”, „/” na początku pominięty, „/” → index.html; null – ścieżka
    /// niedozwolona („..”, „\”, „:”, pusty segment).
    /// </summary>
    public static string? Normalize(string path)
    {
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0)
            path = path[..cut];
        path = Uri.UnescapeDataString(path).Replace('\\', '/').TrimStart('/');
        if (path.Length == 0)
            return "index.html";
        var segments = path.Split('/');
        if (segments.Any(s => s.Length == 0 || s == "." || s == ".." || s.Contains(':')))
            return null;
        return path;
    }

    /// <summary>Typ MIME po rozszerzeniu (zestaw zasobów budowy Vite).</summary>
    public static string ContentType(string path)
    {
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0)
            path = path[..cut];
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" or "" => "text/html; charset=utf-8",
            ".js" or ".mjs" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".ico" => "image/x-icon",
            ".woff2" => "font/woff2",
            ".woff" => "font/woff",
            ".map" => "application/json; charset=utf-8",
            _ => "application/octet-stream",
        };
    }
}
