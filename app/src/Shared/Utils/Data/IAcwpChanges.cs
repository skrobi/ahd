using PzlEv.Shared.Utils.Web;

namespace PzlEv.Shared.Utils.Data;

/// <summary>
/// Zakres okna „Zmiany ACWP”: program; Kind – rodzaj kosztu (Hours / Materials / Other; null – wszystkie); WbsElements – elementy
/// WBS (wiersz struktury z poddrzewem albo element wyniku kontroli; null – cały program); CostElement – jeden cost element (null –
/// wszystkie); PinId – uruchomienie „jest” (null – najnowsze; „było” – poprzednie uruchomienie wcześniejszego tygodnia, jak w przebiegu);
/// Scope – opis zakresu w tytule okna.
/// </summary>
public sealed record AcwpChangesRequest(string Project, string? Kind = null, IReadOnlyCollection<string>? WbsElements = null, string? CostElement = null,
    long? PinId = null, string Scope = "");

/// <summary>
/// „Zmiany ACWP” (docs/funkcjonalnosc.md, F06) – kontrakt modułu Przebiegi dla innych modułów (ekran programu).
/// Rejestruje go moduł Przebiegi (AppServices.Contracts).
/// </summary>
public interface IAcwpChanges
{
    /// <summary>Okno WPF (ekran programu WPF – tylko WebUi.LegacyScreens = [ "projects" ]).</summary>
    void Show(AcwpChangesRequest request);

    /// <summary>Metody Acwp.* ekranu webowego „Zmiany ACWP” (trasa /projects/&lt;kod&gt;/acwp); saveExcel – okno zapisu pliku (tytuł, nazwa).</summary>
    void Register(BridgeRouter router, Func<string, string, string?> saveExcel);
}
