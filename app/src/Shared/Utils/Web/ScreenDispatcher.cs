using System.Text.Json;
using System.Text.RegularExpressions;
using Serilog;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Jedno okno aplikacji z ekranami wszystkich modułów (docs/architektura.md, rozdz. 5.4): wiadomość ekranu niesie „screen” – klucz
/// modułu (albo <see cref="ShellScreen"/> – powłoka: menu). Dispatcher kieruje ją do routera tego modułu, tworzonego przy pierwszej
/// wiadomości (create; null – nieznany ekran). Każdy moduł ma własną białą listę metod – moduły nie widzą nawzajem swoich metod,
/// a ta sama metoda (np. Dictionaries.Get) może działać inaczej w dwóch modułach. Zdarzenia routerów trafiają do send.
/// </summary>
public sealed partial class ScreenDispatcher(Func<string, BridgeRouter?> create, Action<string> send)
{
    /// <summary>Ekran powłoki (menu modułów, Shell.*).</summary>
    public const string ShellScreen = "shell";

    private readonly Dictionary<string, BridgeRouter?> _routers = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Utworzone routery (diagnostyka, testy).</summary>
    public IReadOnlyCollection<BridgeRouter> Routers
    {
        get
        {
            lock (_gate)
                return _routers.Values.OfType<BridgeRouter>().ToList();
        }
    }

    /// <summary>Obsługa wiadomości z ekranu – jak BridgeRouter.HandleAsync (bez wyjątków; null – bez odpowiedzi).</summary>
    public async Task<string?> HandleAsync(string message, CancellationToken cancellation = default)
    {
        string? screen = null;
        string? id = null;
        string? kind = null;
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            screen = Text(root, "screen");
            id = Text(root, "id");
            kind = Text(root, "kind");
        }
        catch (JsonException)
        {
            // Odpowiedź z błędem BadRequest – jak router.
        }

        BridgeRouter? router;
        if (screen is null || !ScreenKey().IsMatch(screen))
            router = null;
        else
        {
            try
            {
                router = Router(screen);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Log.Error(ex, "Ekran {Screen}: nie udało się przygotować metod mostka", screen);
                return kind == "cancel" ? null : Failure(id, BridgeErrorCodes.Internal, $"Ekran {screen} niedostępny ({ex.GetType().Name}) – szczegóły w logu");
            }
        }
        if (router is null)
        {
            if (kind == "cancel")
                return null;
            Log.Warning("Mostek: wiadomość do nieznanego ekranu {Screen}", screen ?? "?");
            return Failure(id, BridgeErrorCodes.BadRequest, $"Nieznany ekran '{screen}'");
        }
        return await router.HandleAsync(message, cancellation).ConfigureAwait(false);
    }

    /// <summary>Router ekranu – tworzony raz; null – nieznany ekran.</summary>
    public BridgeRouter? Router(string screen)
    {
        lock (_gate)
        {
            if (_routers.TryGetValue(screen, out var existing))
                return existing;
            var router = create(screen);
            if (router is not null)
                router.Send = send;
            _routers[screen] = router;
            return router;
        }
    }

    /// <summary>Anuluje trwające wywołania wszystkich ekranów (awaria procesu przeglądarki, zamknięcie okna).</summary>
    public void CancelAll()
    {
        foreach (var router in Routers)
            router.CancelAll();
    }

    private static string Failure(string? id, string code, string message) =>
        JsonSerializer.Serialize(new { kind = "response", id, ok = false, error = new BridgeError(code, message) }, BridgeJson.Options);

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex("^[a-z][a-z0-9-]{1,40}$")]
    private static partial Regex ScreenKey();
}
