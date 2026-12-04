namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Błąd oczekiwany zgłaszany przez metodę mostka (np. brak danych, operacja już trwa): trafia do ekranu jako
/// odpowiedź z kodem i komunikatem dla użytkownika. Inne wyjątki ekran widzi jako „Internal” bez szczegółów (są w logu).
/// </summary>
public sealed class BridgeException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
