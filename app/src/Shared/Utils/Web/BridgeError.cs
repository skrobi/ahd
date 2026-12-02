namespace PzlEv.Shared.Utils.Web;

/// <summary>Błąd w odpowiedzi mostka: kod (BridgeErrorCodes albo kod metody) i komunikat dla użytkownika.</summary>
public sealed record BridgeError(string Code, string Message);
