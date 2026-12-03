using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Serilog;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Mostek ekran webowy (React w WebView2) ↔ C# (docs/architektura.md, rozdz. 5.4). Ekran wywołuje wyłącznie metody
/// zarejestrowane tutaj przez moduł (biała lista „Obszar.Operacja”, np. Import.GetHistory) – nie ma dostępu do innych
/// metod C#, SQL ani plików. Wiadomości to koperty JSON (tekst):
/// <code>
/// ekran → C#:  {"kind":"request","id":"r1","screen":"import","method":"Import.GetHistory","params":{…}}   {"kind":"cancel","id":"r1","screen":"import"}
/// C# → ekran:  {"kind":"response","id":"r1","ok":true,"result":…}   {"kind":"response","id":"r1","ok":false,"error":{"code","message"}}
///              {"kind":"event","event":"Import.Progress","screen":"import","payload":…}
/// </code>
/// „screen” – klucz modułu: jedno okno z wieloma ekranami modułów, każdy moduł ma własny router (ScreenDispatcher).
/// Metody działają poza wątkiem okna (Task.Run); każde wywołanie trafia do logu (metoda, czas, wynik – bez treści parametrów).
/// Niezależny od okna i WebView2 – host (Shared/Utils/Ui/Web) tylko przekazuje tekst.
/// </summary>
public sealed partial class BridgeRouter(string screen)
{
    private readonly Dictionary<string, Func<JsonElement?, CancellationToken, Task<object?>>> _methods = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pending = new();
    private readonly ILogger _log = Log.ForContext("Module", screen).ForContext("Bridge", screen);

    /// <summary>Ekran (klucz modułu) – w logu.</summary>
    public string Screen { get; } = screen;

    /// <summary>Wysłanie wiadomości do ekranu (zdarzenia) – ustawia host; null = ekran niepodłączony, zdarzenie pominięte.</summary>
    public Action<string>? Send { get; set; }

    /// <summary>Zarejestrowane metody (diagnostyka, testy).</summary>
    public IReadOnlyCollection<string> Methods => _methods.Keys;

    /// <summary>Metoda z parametrami typu TParams (JSON → rekord; brak / nieznane pola = InvalidParams).</summary>
    public BridgeRouter Register<TParams, TResult>(string method, Func<TParams, CancellationToken, Task<TResult>> handler)
    {
        Add(method, async (json, ct) =>
        {
            TParams? value;
            try
            {
                value = json is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } element
                    ? element.Deserialize<TParams>(BridgeJson.Options)
                    : default;
            }
            catch (JsonException ex)
            {
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Niepoprawne parametry {method}: {ex.Message}");
            }
            if (value is null)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Brak parametrów {method}");
            return await handler(value, ct).ConfigureAwait(false);
        });
        return this;
    }

    /// <summary>Metoda bez parametrów.</summary>
    public BridgeRouter Register<TResult>(string method, Func<CancellationToken, Task<TResult>> handler)
    {
        Add(method, async (_, ct) => await handler(ct).ConfigureAwait(false));
        return this;
    }

    /// <summary>Zdarzenie do ekranu (np. Import.Progress) – z dowolnego wątku.</summary>
    public void Publish<T>(string eventName, T payload)
    {
        if (!MethodName().IsMatch(eventName))
            throw new ArgumentException($"Nazwa zdarzenia '{eventName}' – oczekiwane Obszar.Zdarzenie", nameof(eventName));
        var send = Send;
        if (send is null)
        {
            _log.Debug("Bridge {Screen}: zdarzenie {Event} pominięte – ekran niepodłączony", Screen, eventName);
            return;
        }
        send(JsonSerializer.Serialize(new { kind = "event", @event = eventName, screen = Screen, payload }, BridgeJson.Options));
    }

    /// <summary>
    /// Obsługa wiadomości z ekranu. Zwraca odpowiedź do wysłania (JSON) albo null (anulowanie – bez odpowiedzi).
    /// Nie rzuca wyjątków: każdy błąd to odpowiedź ok=false.
    /// </summary>
    public async Task<string?> HandleAsync(string message, CancellationToken cancellation = default)
    {
        string? id = null;
        string? method = null;
        JsonElement? parameters = null;
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            id = Text(root, "id");
            var kind = Text(root, "kind");
            if (kind == "cancel")
            {
                if (id is not null && _pending.TryGetValue(id, out var running))
                {
                    _log.Information("Bridge {Screen}: anulowanie {Id}", Screen, id);
                    await running.CancelAsync().ConfigureAwait(false);
                }
                return null;
            }
            method = Text(root, "method");
            if (kind != "request" || id is null || method is null)
                return Failure(id, method, BridgeErrorCodes.BadRequest, "Niepoprawna wiadomość mostka", 0);
            if (root.TryGetProperty("params", out var p))
                parameters = p.Clone();
        }
        catch (JsonException)
        {
            return Failure(id, method, BridgeErrorCodes.BadRequest, "Wiadomość mostka nie jest poprawnym JSON", 0);
        }

        if (!_methods.TryGetValue(method, out var handler))
            return Failure(id, method, BridgeErrorCodes.UnknownMethod, $"Metoda {method} nie jest dostępna na tym ekranie", 0);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        _pending[id] = cts;
        var watch = Stopwatch.StartNew();
        try
        {
            // Poza wątkiem okna – metody czytają bazę, pliki, SharePoint (docs/architektura.md, rozdz. 5.3 „Responsywność”).
            var result = await Task.Run(() => handler(parameters, cts.Token), cts.Token).ConfigureAwait(false);
            _log.Information("Bridge {Screen}: {Method} [{Id}] ok, {Ms} ms", Screen, method, id, watch.ElapsedMilliseconds);
            return JsonSerializer.Serialize(new { kind = "response", id, ok = true, result }, BridgeJson.Options);
        }
        catch (BridgeException ex)
        {
            return Failure(id, method, ex.Code, ex.Message, watch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return Failure(id, method, BridgeErrorCodes.Cancelled, "Anulowano", watch.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.Error(ex, "Bridge {Screen}: {Method} [{Id}] błąd po {Ms} ms", Screen, method, id, watch.ElapsedMilliseconds);
            return Failure(id, method, BridgeErrorCodes.Internal, $"Błąd aplikacji ({ex.GetType().Name}) – szczegóły w logu", watch.ElapsedMilliseconds, logged: true);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>Anuluje wszystkie trwające wywołania (np. zamknięcie ekranu, awaria procesu przeglądarki).</summary>
    public void CancelAll()
    {
        foreach (var cts in _pending.Values)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void Add(string method, Func<JsonElement?, CancellationToken, Task<object?>> handler)
    {
        if (!MethodName().IsMatch(method))
            throw new ArgumentException($"Nazwa metody '{method}' – oczekiwane Obszar.Operacja (np. Import.GetHistory)", nameof(method));
        if (!_methods.TryAdd(method, handler))
            throw new InvalidOperationException($"Metoda {method} zarejestrowana dwukrotnie");
    }

    private string Failure(string? id, string? method, string code, string message, long ms, bool logged = false)
    {
        if (!logged)
            _log.Warning("Bridge {Screen}: {Method} [{Id}] {Code}: {Message} ({Ms} ms)", Screen, method ?? "?", id ?? "?", code, message, ms);
        return JsonSerializer.Serialize(new { kind = "response", id, ok = false, error = new BridgeError(code, message) }, BridgeJson.Options);
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex("^[A-Z][A-Za-z0-9]{1,40}\\.[A-Z][A-Za-z0-9]{1,60}$")]
    private static partial Regex MethodName();
}
