namespace PzlEv.Shared.Utils.Web;

/// <summary>Kody błędów mostka wspólne dla wszystkich metod (ekran: app/web/src/bridge/types.ts).</summary>
public static class BridgeErrorCodes
{
    /// <summary>Wiadomość nie jest poprawną kopertą mostka.</summary>
    public const string BadRequest = "BadRequest";

    /// <summary>Metoda nie jest zarejestrowana dla tego ekranu (biała lista).</summary>
    public const string UnknownMethod = "UnknownMethod";

    /// <summary>Parametry nie pasują do typu metody.</summary>
    public const string InvalidParams = "InvalidParams";

    /// <summary>Wywołanie anulowane (przez ekran albo zamknięcie).</summary>
    public const string Cancelled = "Cancelled";

    /// <summary>Nieoczekiwany błąd aplikacji – szczegóły tylko w logu.</summary>
    public const string Internal = "Internal";
}
