using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Files;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Zakładka Wskaźniki ekranu programu – wspólna dla ekranu WPF (ProjectDetailViewModel) i webowego (ProjectOverviewService):
/// kafelki wskaźników w grupach jak w tabeli struktury i opisy statusu danych (waluta, produkcja).
/// </summary>
public static class ProjectIndicators
{
    /// <summary>Wskaźniki EV – liczone w przebiegach (docs/ev-obliczenia.md); do tego czasu kafelki bez wartości.</summary>
    private static readonly IReadOnlyList<KpiTile> EvKpis =
        new[] { "BCWS", "BCWP", "CPI", "SPI", "EAC" }.Select(k => new KpiTile(k, "—", "po obliczeniu EV w przebiegu", Pending: true)).ToList();

    /// <summary>
    /// Wskaźniki w grupach Operational EV, Materials, Financial EV z podsumowania struktury. costsError – koszty niedostępne
    /// (ACWP bez wartości z powodem); processAcwp – opis ACWP wariantu procesu (np. CAS), null – opis wspólny.
    /// </summary>
    public static IReadOnlyList<KpiGroup> Kpis(StructureSummary summary, string? costsError, string? currency, string costsField, ApprovedActuals? approved,
        string? processAcwp)
    {
        static string Amount(decimal value) => PolishNumber.ToDisplay(Math.Round(value, 2));
        return
        [
            new KpiGroup(StructureColumns.OperationalEv, [new KpiTile("BAC HOURS", Amount(summary.BacHours), "budżet godzin – Harmonogram i budżet")]),
            new KpiGroup(StructureColumns.Materials, [new KpiTile("BAC MATERIAL", Amount(summary.BacMaterial), "budżet materiałów")]),
            new KpiGroup(StructureColumns.FinancialEv,
            [
                new KpiTile("BAC", Amount(summary.Bac), "budżet kosztowy – Harmonogram i budżet"),
                costsError is null
                    ? new KpiTile("ACWP", Amount(summary.Acwp), processAcwp
                        ?? $"koszt rzeczywisty narastająco – {ProjectSettings.SetOf(costsField).AmountColumn}, {currency ?? ProjectSettings.CurrencyOf(costsField)}; "
                           + $"{(approved is { } a ? $"dane zatwierdzone w przebiegu {a.RunCode} #{a.PinNo}" : "ostatni import ACTUALS (niezatwierdzone)")}, bez wykluczeń")
                    : new KpiTile("ACWP", "—", costsError, Pending: true),
                new KpiTile("Koszt bez WP", Amount(summary.AcwpWithoutWp + summary.AcwpOutside),
                    $"bez przypisania do WP: {Amount(summary.AcwpWithoutWp)} (brak WP / kilka WP – O45); elementy CES spoza nakładki: {Amount(summary.AcwpOutside)}"),
                .. EvKpis,
            ]),
        ];
    }

    /// <summary>Waluta projektu w statusie: kod z danych ACTUALS i zestaw walutowy („Parametry projektu”).</summary>
    public static string CurrencyInfo(string costsField, string? currency, string? currencyProblem)
    {
        var set = ProjectSettings.SetOf(costsField);
        return currencyProblem is not null ? $"Waluta: ⚠ kilka walut ({set.CurrencyColumn})" : $"Waluta: {currency ?? "—"} ({set.CurrencyColumn} / {set.AmountColumn})";
    }

    public static string CurrencyDetails(string costsField, string? currency, string? currencyProblem) => currencyProblem
        ?? $"Zestaw walutowy ACTUALS (Konfiguracja → „Parametry programu”): kwota {ProjectSettings.SetOf(costsField).AmountColumn}, waluta z kolumny "
           + $"{ProjectSettings.SetOf(costsField).CurrencyColumn} ostatniego importu ACTUALS programu{(currency is null ? " – brak danych" : "")}. "
           + "W tej walucie: ACWP, raport kosztów, materiały z vAPD (USD przeliczone kursem bieżącym), BAC Material, BAC Cost, ETC Cost i EAC; "
           + "kwoty „Harmonogram i budżet” zapisują walutę programu (wpisane w innej walucie – przeliczone).";

    /// <summary>Dane produkcyjne (PZLPROD na żywo): chwila odczytu albo powód braku; null – wczytywanie.</summary>
    public static string ProductionInfo(ProductionData? production) => production is null ? "Produkcja: wczytywanie…"
        : production.Error is null ? $"Produkcja (PZLPROD) {production.ReadAt:yyyy-MM-dd HH:mm}" : "Produkcja: brak danych";

    public static string ProductionDetails(ProductionData? production) => production is null ? ""
        : (production.Error ?? $"Operational EV i Actual Material odczytane na żywo z PZLPROD (LOG.vAHDD, LOG.vAPD) o {production.ReadAt:yyyy-MM-dd HH:mm} – " +
            $"elementów z danymi: {production.ByPspnr.Count}. Ponowny odczyt: „Odśwież P1S i koszty”.")
          + (production.Note is { } note ? $"\nUwaga: {note}" : "")
          + "\nZapytanie: sql/pzlprod/produkcja.sql; parametry – słowniki „Wskaźniki DJK” i „Parametry produkcji”; wydzielenia (np. Paint) – węzły wirtualne nakładki z kodem P1S ELEMENT_P1S.NAZWA.CPLGR.";
}
