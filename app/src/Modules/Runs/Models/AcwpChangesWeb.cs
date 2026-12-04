namespace PzlEv.Modules.Runs.Models;

/// <summary>
/// Zakres i wybór porównania ekranu „Zmiany ACWP” (mostek Acwp.*): program; Kind – rodzaj kosztu (null – wszystkie); WbsElements – elementy WBS
/// (wiersz struktury z poddrzewem; null – cały program); CostElement – jeden cost element; PinId – uruchomienie „jest” przy pierwszym wczytaniu
/// (wynik kontroli przebiegu); Mode – „runs” (dwa uruchomienia) albo „periods” (okres do okresu); Before / After / PeriodPin – uruchomienia,
/// BeforePeriod / AfterPeriod – okresy „RRRR/MM” (null – domyślne); OnlyChanges – bez pozycji bez zmiany.
/// </summary>
public sealed record AcwpQuery(
    string Project,
    string? Kind = null,
    IReadOnlyList<string>? WbsElements = null,
    string? CostElement = null,
    long? PinId = null,
    string Mode = AcwpModes.Runs,
    long? Before = null,
    long? After = null,
    long? PeriodPin = null,
    string? BeforePeriod = null,
    string? AfterPeriod = null,
    bool OnlyChanges = true);

public static class AcwpModes
{
    public const string Runs = "runs";
    public const string Periods = "periods";
}

/// <summary>Uruchomienie do wyboru: opis (kod, numer, data, zamknięcie okresu).</summary>
public sealed record AcwpPinView(long PinId, string Label, bool IsPeriodClose);

/// <summary>Kwota „było” / „jest”, zmiana i zmiana % (null – „było” równe 0).</summary>
public sealed record AcwpAmount(string Label, decimal Before, decimal After, decimal Delta, decimal? Percent);

/// <summary>Przyrosty rodzaju w okresach wykresu: kwota, średnia z poprzednich okresów, skok.</summary>
public sealed record AcwpSeriesView(string Kind, IReadOnlyList<decimal> Amounts, IReadOnlyList<decimal> Averages, IReadOnlyList<bool> Jumps);

/// <summary>Wykres przyrostów: uruchomienie danych, okresy, serie rodzajów, koszt skumulowany na koniec okresu, opis.</summary>
public sealed record AcwpChartView(string Source, IReadOnlyList<string> Periods, IReadOnlyList<AcwpSeriesView> Series, IReadOnlyList<decimal> Cumulative, string Note);

/// <summary>Skok przyrostu (sygnał w podsumowaniu): rodzaj, okres, przyrost, średni przyrost.</summary>
public sealed record AcwpJumpView(string Kind, string Period, decimal Amount, decimal Average);

/// <summary>
/// Podsumowanie (poziom 1): Message – brak danych (bez uruchomień); wybrane porównanie (wartości domyślne wypełnione), opisy stron „było” / „jest”,
/// ACWP razem i rodzaje, wykres przyrostów, skoki, opis zakresu i ograniczeń.
/// </summary>
public sealed record AcwpOverview(
    string Project,
    string? Message,
    string Mode,
    IReadOnlyList<AcwpPinView> Pins,
    long? Before,
    long? After,
    long? PeriodPin,
    IReadOnlyList<string> Periods,
    string? BeforePeriod,
    string? AfterPeriod,
    string BeforeLabel,
    string AfterLabel,
    AcwpAmount? Total,
    IReadOnlyList<AcwpAmount> Kinds,
    AcwpChartView? Chart,
    IReadOnlyList<AcwpJumpView> Jumps,
    string Note);

/// <summary>Poziom drzewa zmian: Path – etykiety pozycji od rodzaju w dół (puste – rodzaje); Limit – pierwsze N pozycji (null – wszystkie).</summary>
public sealed record AcwpLevelRequest(AcwpQuery Query, IReadOnlyList<string>? Path = null, int? Limit = null);

/// <summary>Pozycja poziomu: etykieta, było / jest / zmiana, czy ma poziom niżej.</summary>
public sealed record AcwpItemView(string Label, decimal Before, decimal After, decimal Delta, bool HasChildren);

/// <summary>
/// Poziom drzewa zmian (poziom 2 – „Skąd zmiana”): nazwa poziomu (Rodzaj, Cost element, Element WBS, Okres), pozycje od największej |zmiany|,
/// pozostałe poza limitem (suma i liczba), suma poziomu.
/// </summary>
public sealed record AcwpLevelView(string Level, IReadOnlyList<AcwpItemView> Items, AcwpAmount? Rest, int RestCount, AcwpAmount Total);

/// <summary>
/// Linie źródłowe pozycji (poziom 3): Path – pozycja (puste – cały zakres porównania); Rest – pozostałe pozycje poziomu Path poza Limit;
/// State – tylko linie w stanie (AcwpLineStates; null – jak OnlyChanges zapytania).
/// </summary>
public sealed record AcwpLinesRequest(AcwpQuery Query, IReadOnlyList<string>? Path = null, bool Rest = false, int? Limit = null, string? State = null);

/// <summary>Linia źródłowa: stan, kwota i ilość „było” / „jest”, zmiana, pola linii („jest”, usuniętej – „było”), plik i wiersz.</summary>
public sealed record AcwpLineView(
    string State,
    decimal? BeforeAmount,
    decimal? AfterAmount,
    decimal Delta,
    decimal? BeforeQuantity,
    decimal? AfterQuantity,
    string? WbsElement,
    string? CostElement,
    string Period,
    string? CreatedOn,
    string? CostElementName,
    string? CoObjectName,
    string? Currency,
    decimal? ValueTranCurr,
    string? PartnerObject,
    string? OriginalMaterial,
    string? PurchaseOrder,
    string? Invoice,
    string? Order,
    string File,
    int Row);

/// <summary>Strona porównania linii: „było” / „jest”, liczba i suma linii, porównano tylko największe linie zapytania.</summary>
public sealed record AcwpSideView(string Side, int Lines, decimal Sum, bool Truncated);

/// <summary>Linie źródłowe pozycji: opis, liczba komórek, strony, liczby stanów, linie (do AcwpChangesApi.LineCount, od największej zmiany).</summary>
public sealed record AcwpLinesView(string Title, int Cells, IReadOnlyList<AcwpSideView> Sides, int New, int Removed, int Changed, int Unchanged, int Shown,
    int Matching, IReadOnlyList<AcwpLineView> Lines);

/// <summary>Wynik „Do Excela”: zapisano, komunikat, ścieżka pliku.</summary>
public sealed record AcwpExportResult(bool Done, string Message, string? Path);
