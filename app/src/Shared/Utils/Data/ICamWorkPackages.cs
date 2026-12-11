namespace PzlEv.Shared.Utils.Data;

/// <summary>CAM: numer (kolumna CAM słownika „WP i CAM” – numer znaczka), nazwisko i e-mail ze słownika „Osoby” (brak – numer, bez adresu).</summary>
public sealed record CamPerson(string Code, string Name, string? Email = null)
{
    public string Label => Name == Code ? Code : $"{Name} ({Code})";
}

/// <summary>
/// WP przypisany CAM-owi w programie – dane struktury programu (docs/performance-objectives.md, rozdz. 4.2) dla modułu CAM:
/// daty baseline i prognozy, budżet (godziny, materiały, koszt), BCWS / BCWP (podgląd EV struktury), ACWP (razem, robocizna,
/// materiały), godziny poniesione (CATS, a bez produkcji – Actual DLH z ACTUALS), ETC (wpis w „Harmonogram i budżet”
/// albo z produkcji), ETC z produkcji, materiały niedostarczone vAPD według roku dostawy, stawka godziny według roku (Labor Rate ×
/// Overhead ze „Stawki wydziałów” MPK WP, przeliczona do waluty programu). Kwoty w walucie programu (zestaw walutowy ACTUALS);
/// ToPln / ToUsd – przelicznik waluty programu (kurs bieżący, null – brak kursu); DataNote – braki danych (np. bez PZLPROD);
/// ProductionEtcByYear – ETC z produkcji według planowanego roku poniesienia (vAHDD R; 0 – bez roku); PlanStart / PlanFinish –
/// MIN / MAX DATA_PLAN zleceń WP (prognoza terminów, gdy nie jest wpisana); Finished – WP zakończony (status struktury z dat
/// rzeczywistych) – nie wymaga estymacji w cyklu; WeeklyCycle – program estymuje co tydzień (przebieg programu – RunDefinitions.CamWeekly);
/// ActualStart / ActualFinish – daty rzeczywiste WP ze struktury (wpisane w „Harmonogram i budżet” albo z produkcji).
/// Część CAM-a (CamParts): Cam – CAM tej części, Kinds – rodzaje kosztu, które estymuje (null – wszystkie: godziny, materiały, inne
/// koszty), Main – część CAM-a głównego WP (daty: prognoza i daty rzeczywiste); OtherEtc – inne koszty do poniesienia (ETC OTHER);
/// MaterialOverheadEtc – narzut materiałowy do poniesienia (ETC MATERIAL OVERHEAD); AcwpMaterialOverhead – ACWP Materials Overhead.
/// </summary>
public sealed record CamWorkPackage(
    string Project,
    string ProjectName,
    string Wp,
    string Name,
    string Cam,
    string? Mpk,
    string? Currency,
    string? BaselineStart,
    string? BaselineFinish,
    string? ForecastStart,
    string? ForecastFinish,
    decimal BacHours,
    decimal BacMaterial,
    decimal Bac,
    decimal? Bcws,
    decimal? Bcwp,
    decimal Acwp,
    decimal AcwpLabor,
    decimal AcwpMaterial,
    decimal? ActualHours,
    bool Production,
    decimal? ProductionEtcHours,
    decimal? EtcHours,
    decimal? MaterialEtc,
    decimal? EtcCost,
    IReadOnlyDictionary<int, decimal> UndeliveredByYear,
    IReadOnlyDictionary<int, decimal> HourRates,
    decimal? ToPln,
    decimal? ToUsd,
    string? DataNote,
    IReadOnlyDictionary<int, decimal>? ProductionEtcByYear = null,
    string? PlanStart = null,
    string? PlanFinish = null,
    bool Finished = false,
    bool WeeklyCycle = false,
    string? ActualStart = null,
    string? ActualFinish = null,
    IReadOnlyList<char>? Kinds = null,
    bool Main = true,
    decimal? OtherEtc = null,
    decimal? MaterialOverheadEtc = null,
    decimal AcwpMaterialOverhead = 0)
{
    /// <summary>Rodzaje kosztu tej części (CamParts.Hours / Materials / MaterialOverhead / Other).</summary>
    public IReadOnlyList<char> Parts => Kinds ?? CamParts.All;

    public bool Has(char kind) => Parts.Contains(kind);
}

/// <summary>
/// Podział estymacji WP między CAM-ów według rodzaju kosztu (docs/slowniki.md, rozdz. 3 – „WP i CAM”: CAM Hours, CAM Materials, CAM Materials Overhead, CAM Other;
/// puste – CAM główny): każdy CAM estymuje swoje rodzaje, CAM główny także daty WP.
/// </summary>
public static class CamParts
{
    public const char Hours = 'H';
    public const char Materials = 'M';
    public const char MaterialOverhead = 'V';
    public const char Other = 'O';

    public static IReadOnlyList<char> All { get; } = [Hours, Materials, MaterialOverhead, Other];

    /// <summary>
    /// Części WP: CAM → rodzaje kosztu (kolejność H, M, V, O; null – wszystkie) i czy to CAM główny. CAM główny jest zawsze częścią (choćby
    /// bez rodzajów – daty); bez CAM-a głównego – tylko rodzaje z własnym CAM-em.
    /// </summary>
    public static IReadOnlyList<(string Cam, IReadOnlyList<char>? Kinds, bool Main)> Split(string? main, string? hours, string? materials, string? other,
        string? materialOverhead = null)
    {
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        main = Clean(main);
        var owners = new[]
        {
            (Hours, Clean(hours) ?? main), (Materials, Clean(materials) ?? main), (MaterialOverhead, Clean(materialOverhead) ?? main), (Other, Clean(other) ?? main),
        };
        var parts = new List<(string Cam, IReadOnlyList<char>? Kinds, bool Main)>();
        foreach (var cam in new[] { main }.Concat(owners.Select(o => o.Item2)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var kinds = owners.Where(o => string.Equals(o.Item2, cam, StringComparison.OrdinalIgnoreCase)).Select(o => o.Item1).ToList();
            parts.Add((cam, kinds.Count == All.Count ? null : kinds, string.Equals(cam, main, StringComparison.OrdinalIgnoreCase)));
        }
        return parts;
    }

    /// <summary>Opis rodzajów części (null – wszystkie): „godziny, materiały”; bez rodzajów – „daty”.</summary>
    public static string? Text(IReadOnlyList<char>? kinds) =>
        kinds is null || kinds.Count == All.Count ? null
        : kinds.Count == 0 ? "daty"
        : string.Join(", ", kinds.Select(k => k switch { Hours => "godziny", Materials => "materiały", MaterialOverhead => "narzut materiałowy", _ => "inne koszty" }));
}

/// <summary>
/// Zadanie (Task) struktury programu pod wierszem WP albo wierszem w jego wnętrzu (docs/performance-objectives.md, rozdz. 4.2b) – do
/// odhaczania przez CAM-a w formularzu estymacji: ParentId / Parent – wiersz rodzica (identyfikator i nazwa), OnWp – rodzicem jest wiersz WP
/// (najwyżej w drzewie); TaskId / Version – wersja, na której pracuje CAM (kontrola równoczesnej zmiany).
/// </summary>
public sealed record CamTask(long TaskId, int Version, string ParentId, string Parent, bool OnWp, string Name, decimal Weight, decimal PercentComplete,
    DateOnly? BaselineStart, DateOnly? BaselineFinish, DateOnly? ActualStart, DateOnly? ActualFinish);

/// <summary>Postęp zadania podany przez CAM-a: % Complete (0–100) i daty rzeczywiste; Version – wersja, z której CAM zaczynał.</summary>
public sealed record CamTaskProgress(long TaskId, int Version, decimal PercentComplete, DateOnly? ActualStart, DateOnly? ActualFinish);

/// <summary>
/// Moduł CAM – WP CAM-ów we wszystkich programach i przekazanie zatwierdzonej estymacji do struktury programu (słownik
/// „Harmonogram i budżet”). Rejestruje moduł Projekty (AppServices.Contracts), używa moduł CAM.
/// </summary>
public interface ICamWorkPackages
{
    /// <summary>Osoby przypisane jako CAM (także CAM rodzaju kosztu) w „WP i CAM” programów, po nazwisku.</summary>
    IReadOnlyList<CamPerson> Cams();

    /// <summary>
    /// Części WP CAM-a we wszystkich programach (CamParts – rodzaje kosztu, które estymuje; struktura każdego programu z jego danymi); program
    /// bez danych – pominięty z notatką w DataNote. Koszty i produkcja programu mogą pochodzić z wcześniejszego odczytu (sesja struktury
    /// programu); refresh – odczyt od nowa.
    /// </summary>
    IReadOnlyList<CamWorkPackage> WorkPackages(string cam, bool refresh = false);

    /// <summary>
    /// Szybka lista zadań CAM-a: WP programów z kosztami i produkcją już w pamięci – pełne, pozostałych programów – bez kosztów ACTUALS
    /// i produkcji PZLPROD (Pending – te programy, do doczytania ProgramWorkPackages); refresh – wszystkie programy do doczytania.
    /// </summary>
    (IReadOnlyList<CamWorkPackage> Wps, IReadOnlyList<string> Pending) QuickWorkPackages(string cam, bool refresh = false) => (WorkPackages(cam, refresh), []);

    /// <summary>Części WP CAM-a w jednym programie z kosztami i produkcją (doczytanie programu z listy Pending); refresh – od nowa.</summary>
    IReadOnlyList<CamWorkPackage> ProgramWorkPackages(string cam, string project, bool refresh = false) =>
        [.. WorkPackages(cam, refresh).Where(w => string.Equals(w.Project, project, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// Części WP z przypisanym CAM-em w programie (project null – we wszystkich programach; WP z kilkoma CAM-ami rodzajów kosztu – część
    /// na każdego) – estymacje wymagane w cyklu i postęp: struktura bez
    /// kosztów ACTUALS (ACWP, waluta programu – puste), z datami, statusem i produkcją.
    /// </summary>
    IReadOnlyList<CamWorkPackage> ProjectWorkPackages(string? project);

    /// <summary>
    /// Zatwierdzona estymacja części WP do „Harmonogram i budżet” programu: ETC HOURS, ETC MATERIAL, ETC OTHER (kwoty w walucie currency),
    /// Forecast Start / Koniec, Actual Start / Koniec (daty rzeczywiste podane przez CAM-a) – nowa wersja wiersza WP (historia słownika);
    /// null – kolumna bez zmiany (rodzaj kosztu innego CAM-a). Zwraca błąd zapisu albo null.
    /// </summary>
    string? ApplyEstimate(string project, string wp, decimal? etcHours, decimal? materialEtc, string? currency, DateOnly? forecastStart,
        DateOnly? forecastFinish, DateOnly? actualStart = null, DateOnly? actualFinish = null, decimal? otherEtc = null, decimal? materialOverheadEtc = null);

    /// <summary>Bieżące zadania pod wierszem WP i wierszami w jego wnętrzu (kolejność jak w strukturze); brak – pusta lista.</summary>
    IReadOnlyList<CamTask> Tasks(string project, string wp) => [];

    /// <summary>
    /// Postęp zadań WP od CAM-a: tylko % Complete i daty rzeczywiste zadań tego WP (nazwy, wagi i rodzica zmienia Struktura) – nowe wersje
    /// zadań w jednej transakcji, z kontrolą równoczesnej zmiany. Zwraca błąd albo null.
    /// </summary>
    string? SaveTaskProgress(string project, string wp, IReadOnlyList<CamTaskProgress> progress) => "Zadania struktury są niedostępne.";
}
