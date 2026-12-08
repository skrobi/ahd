using System.Text.Json.Serialization;
using PzlEv.Modules.Cam.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Files;

namespace PzlEv.Modules.Cam.Services;

/// <summary>Kafelek („Co trafi do Finansów”, kontekst WP, wyniki EV): etykieta, wartość, poziom (Tone: "", "ok", "warn", "crit").</summary>
public sealed record SummaryTile(string Label, string Value, string Tone = "");

/// <summary>Wiersz listy zadań cyklu: status (Tone – kolor pigułki), WP, czego brakuje, stan, ETC, akcja; Item – zadanie (tylko w C#).</summary>
public sealed record CamWorkRow([property: JsonIgnore] CamWorkItem Item, string Status, string Tone, string Name, string Code, string Missing, string State,
    string EtcHours, string EtcMaterial, string Action, bool ToDo, string EtcOther = "—", string? Part = null, string EtcOverhead = "—")
{
    public string Project => Item.Wp.Project;

    public string Wp => Item.Wp.Wp;
}

/// <summary>Wiersz postępu estymacji (program albo CAM): wymagane WP, zatwierdzone, wysłane, u CAM-a, brak, % zatwierdzonych; Tone – kolor %.</summary>
public sealed record CamProgressRow(string Name, int Required, int Approved, int Sent, int AtCam, int Missing, string Percent, string Tone);

/// <summary>Postęp estymacji cyklu we wszystkich programach: po programach (z wierszem „Razem”), po CAM-ach, podsumowanie.</summary>
public sealed record CamProgress(IReadOnlyList<CamProgressRow> ByProgram, IReadOnlyList<CamProgressRow> ByCam, string Summary);

/// <summary>Wiersz tabeli wyników EV (WP albo suma): teksty wartości w walucie wyników i poziomy odchyleń CPI / SPI / VAC.</summary>
public sealed record CamResultRow(string Program, string Wp, string Name, string Finish, bool FinishShifted, string Complete, string Spent, string Bac,
    string Bcws, string Bcwp, string Acwp, string Cv, string Sv, string Cpi, string? CpiTone, string Spi, string? SpiTone, string Etc, string Eac, string Ieac,
    string Vac, bool VacNegative, bool IsTotal = false);

/// <summary>Odchylenie WP do wyjaśnienia (CPI / SPI poniżej progów).</summary>
public sealed record CamDeviation(string Level, string Tone, string Title, string Text);

/// <summary>Wyniki EV CAM-a w wybranym zakresie i walucie: wiersze, kafelki sum, odchylenia, uwagi.</summary>
public sealed record CamResultsData(IReadOnlyList<CamResultRow> Rows, IReadOnlyList<SummaryTile> Tiles, IReadOnlyList<CamDeviation> Deviations, string Note);

/// <summary>Stawka i koszt wiersza roku godzin w formularzu: Fallback – stawka z innego roku albo brak.</summary>
public sealed record CamYearCost(int Year, string Rate, bool Fallback, string Cost);

/// <summary>Wyliczenia formularza estymacji: koszty lat godzin, „Co trafi do Finansów”, koniec wobec baseline, etykieta uzasadnienia, braki do wysłania.</summary>
public sealed record CamEditorCalc(IReadOnlyList<CamYearCost> HourCosts, IReadOnlyList<SummaryTile> Summary, string FinishNote, bool FinishShifted,
    string JustificationLabel, string Errors);

/// <summary>
/// Teksty i wyliczenia ekranu webowego CAM (CamApi): lista zadań, postęp estymacji,
/// wyniki EV, formularz estymacji WP (docs/funkcjonalnosc.md, moduł CAM).
/// </summary>
public static class CamScreen
{
    public static string CycleText(CamCycle? cycle, CamCycle? weekly) => cycle is null ? ""
        : $"Cykl: zamknięcie okresu {cycle.Period}" + (cycle.Deadline is { } d ? $" · termin {d:yyyy-MM-dd}" : " · termin – brak tygodnia zamykającego w kalendarzu")
          + (weekly is { } w ? $" · programy tygodniowe: tydzień {w.Period}" + (w.Deadline is { } wd ? $", termin {wd:yyyy-MM-dd}" : "") : "");

    /// <summary>
    /// Cykle listy zadań: programy CAM-a z otwartą estymacją (przebieg doszedł do etapu ETC) – cykl i termin każdego; bez nich – dlaczego
    /// lista jest pusta.
    /// </summary>
    public static string CyclesText(IReadOnlyDictionary<string, CamCycle> cycles, IReadOnlyList<CamWorkPackage> wps)
    {
        var mine = wps.Select(w => w.Project).Distinct(StringComparer.OrdinalIgnoreCase).Where(cycles.ContainsKey)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        if (mine.Count == 0)
            return "Żaden program nie czeka teraz na Twoje estymacje – zadania pojawią się, gdy przebieg programu dojdzie do etapu ETC.";
        return "Estymacje: " + string.Join(" · ", mine.GroupBy(p => cycles[p].Period).OrderBy(g => g.Key).Select(g =>
            $"{(CamCycles.IsWeek(g.Key) ? "tydzień" : "okres")} {g.Key}" + (cycles[g.First()].Deadline is { } d ? $" (termin {d:yyyy-MM-dd})" : "")
            + $" – {string.Join(", ", g)}"));
    }

    public static string ProgressText(IReadOnlyList<CamWorkItem> items)
    {
        var ready = items.Count(i => i.Estimate.Status is CamStatuses.Sent or CamStatuses.Approved);
        return $"{ready} z {items.Count} WP gotowe (wysłane albo zatwierdzone) · " +
               string.Join(" · ", items.GroupBy(i => i.Estimate.Status).OrderBy(g => CamStatuses.Order(g.Key)).Select(g => $"{g.Key.ToLowerInvariant()}: {g.Count()}"));
    }

    /// <summary>Komunikat po wczytaniu WP CAM-a: brak WP albo dane niepełne.</summary>
    public static string LoadStatus(CamPerson cam, IReadOnlyList<CamWorkPackage> wps) =>
        wps.Count == 0 ? $"{cam.Label} nie ma WP w programach."
        : wps.Select(w => w.DataNote).OfType<string>().FirstOrDefault() is { } note ? $"Dane niepełne: {note}" : "";

    public static CamWorkRow Row(CamWorkItem item)
    {
        var e = item.Estimate;
        var tone = e.Status switch
        {
            CamStatuses.Returned => "crit",
            CamStatuses.ToDo => "warn",
            CamStatuses.Draft => "stale",
            CamStatuses.Sent => "info",
            _ => "ok",
        };
        var state = e.Status switch
        {
            CamStatuses.Returned => $"Zwrócona {e.ReviewedAt?.LocalDateTime:yyyy-MM-dd} ({e.ReviewedBy}): {e.ReviewNote}",
            CamStatuses.ToDo => "Brak estymacji w tym cyklu – propozycja systemu do potwierdzenia albo zmiany.",
            CamStatuses.Draft => $"Szkic zapisany {e.UpdatedAt?.LocalDateTime:yyyy-MM-dd HH:mm} – niewysłany.",
            CamStatuses.Sent => $"Wysłana {e.SubmittedAt?.LocalDateTime:yyyy-MM-dd} – czeka na analityka.",
            _ => $"Zatwierdzona {e.ReviewedAt?.LocalDateTime:yyyy-MM-dd} ({e.ReviewedBy}) – w EV.",
        };
        var missing = string.Join(" · ", item.Checklist.Select(c => c.Done ? $"{c.Item} ✓" : c.Item));
        var hasMaterial = item.Checklist.Any(c => c.Item == "Materiały");
        var hasOther = item.Checklist.Any(c => c.Item == "Inne koszty");
        var hasOverhead = item.Checklist.Any(c => c.Item == "Narzut materiałowy");
        var part = CamParts.Text(item.Wp.Kinds);
        return new CamWorkRow(item, e.Status, tone, item.Wp.Name,
            $"{item.Wp.Wp} · {item.Wp.Project} · {(item.Wp.Production ? "produkcyjny (AHD)" : "bez harmonogramu")}" + (part is null ? "" : $" · Twoja część: {part}"),
            hasMaterial || !item.Wp.Has(CamLineKinds.Material) ? missing : missing + " · materiały – brak w WP", state,
            item.Wp.Has(CamLineKinds.Hours) ? Number(e.Total(CamLineKinds.Hours), 0) + " h" : "—",
            hasMaterial ? $"{Number(e.Total(CamLineKinds.Material), 0)} {item.Wp.Currency}" : "—",
            e.Status switch { CamStatuses.Returned => "Popraw", CamStatuses.ToDo => "Uzupełnij", CamStatuses.Draft => "Kontynuuj", _ => "Podgląd" },
            CamStatuses.Editable(e.Status), hasOther ? $"{Number(e.Total(CamLineKinds.Other), 0)} {item.Wp.Currency}" : "—", part,
            hasOverhead ? $"{Number(e.Total(CamLineKinds.MaterialOverhead), 0)} {item.Wp.Currency}" : "—");
    }

    /// <summary>Postęp estymacji cyklu (wymagane WP – z CAM-em, niezakończone) po programach i po CAM-ach (nazwa CAM-a z listy CAM-ów).</summary>
    public static CamProgress Progress(CamReview review, CamCycle cycle, IReadOnlyList<CamPerson> cams, DateOnly today)
    {
        static CamProgressRow Row(string name, IReadOnlyList<CamReviewItem> items)
        {
            var part = new CamReview(new CamCycle("", null), items);
            var share = part.Required == 0 ? (decimal?)null : part.Approved * 100m / part.Required;
            return new CamProgressRow(name, part.Required, part.Approved, part.Sent, part.AtCam, part.Missing,
                share is { } p ? $"{Math.Round(p, 0)}%" : "—", share is null ? "" : share == 100 ? "ok" : share >= 50 ? "warn" : "crit");
        }
        var required = review.Items.Where(i => i.Required).ToList();
        return new CamProgress(
            [.. required.GroupBy(i => i.Project, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key).Select(g => Row(g.Key, g.ToList())), Row("Razem", required)],
            [.. required.GroupBy(i => i.Cam, StringComparer.OrdinalIgnoreCase)
                .Select(g => Row(cams.FirstOrDefault(c => string.Equals(c.Code, g.Key, StringComparison.OrdinalIgnoreCase))?.Label ?? g.Key, g.ToList()))
                .OrderBy(r => r.Name, StringComparer.CurrentCulture)],
            review.Summary.Replace($"Estymacje CAM {cycle.Period}", $"Wszystkie programy, cykl {cycle.Period}") +
            (review.Overdue(today) ? " · termin minął" : "") +
            ". Decyzje (zatwierdź, zwróć, otwórz ponownie) – etap „Estymacje CAM” w przebiegu programu.");
    }

    /// <summary>Waluta wyników: domyślnie waluta programu (gdy wspólna), wybrana przez użytkownika zostaje; waluta programu niemożliwa – PLN.</summary>
    public static CamCurrency Currency(IReadOnlyList<CamWorkPackage> wps, CamCurrency? chosen) =>
        chosen switch
        {
            null => CamResults.SingleCurrency(wps) ? CamCurrency.Program : CamCurrency.Pln,
            CamCurrency.Program when !CamResults.SingleCurrency(wps) => CamCurrency.Pln,
            { } c => c,
        };

    /// <summary>Wyniki EV CAM-a (tasks/F11.5) – tylko odczyt: WP ze wszystkich programów w jednej walucie, sumy z wskaźnikami liczonymi z sum, odchylenia według progów.</summary>
    public static CamResultsData Results(IReadOnlyList<CamWorkPackage> wps, CamScope scope, CamCurrency currency)
    {
        static string K(decimal? v) => v is { } x ? PolishNumber.ToDisplay(Math.Round(x / 1000, 1), 1) : "—";
        static string Signed(decimal? v) => v is { } x ? (x > 0 ? "+" : "") + K(x) : "—";
        static string Index(decimal? v) => v is { } x ? PolishNumber.ToDisplay(Math.Round(x, 2), 2) : "—";
        static string Percent(decimal? v) => v is { } x ? PolishNumber.ToDisplay(Math.Round(x, 0), 0) + "%" : "—";
        CamResultRow Row(string program, string wp, string name, string finish, bool shifted, CamValues v, bool total = false) =>
            new(program, wp, name, finish, shifted, Percent(v.PercentComplete), Percent(v.PercentSpent), K(v.Bac), K(v.Bcws), K(v.Bcwp), K(v.Acwp),
                Signed(v.Cv), Signed(v.Sv), Index(v.Cpi), CamResults.Tone(v.Cpi), Index(v.Spi), CamResults.Tone(v.Spi), K(v.Etc), K(v.Eac), K(v.Ieac),
                Signed(v.Vac), v.Vac is < 0, total);

        var rows = new List<CamResultRow>();
        var deviations = new List<CamDeviation>();
        foreach (var wp in wps.OrderBy(w => w.Project, StringComparer.OrdinalIgnoreCase).ThenBy(w => w.Wp, StringComparer.OrdinalIgnoreCase))
        {
            if (CamResults.Factor(wp, currency) is not { } factor || CamResults.Of(wp, scope, factor) is not { } values)
                continue;
            var shifted = string.CompareOrdinal(wp.ForecastFinish, wp.BaselineFinish) > 0 && wp.BaselineFinish is not null;
            rows.Add(Row(wp.Project, wp.Wp, wp.Name, $"{wp.BaselineFinish ?? "—"} → {wp.ForecastFinish ?? wp.BaselineFinish ?? "—"}", shifted, values));
            var worst = new[] { values.Cpi, values.Spi }.Where(x => x is not null).DefaultIfEmpty().Min();
            if (CamResults.Tone(worst) is "warn" or "crit")
                deviations.Add(new CamDeviation(CamResults.Tone(worst) == "crit" ? "WYJAŚNIJ" : "OSTRZEŻENIE", CamResults.Tone(worst)!,
                    $"{wp.Wp} ({wp.Project}) – CPI {Index(values.Cpi)}, SPI {Index(values.Spi)}",
                    CamResults.Tone(worst) == "crit" ? "Poniżej progu 0,90 – wyjaśnienie odchylenia (przyczyna, wpływ, działania) w uzasadnieniu estymacji."
                        : "Poniżej progu 0,95 – sprawdź estymację i prognozę końca."));
        }
        var (total, skipped) = CamResults.Total(wps, scope, currency);
        if (rows.Count > 0)
            rows.Add(Row("Razem", $"{rows.Count} WP", "", "", false, total, total: true));
        var unit = currency switch { CamCurrency.Pln => "tys. PLN", CamCurrency.Usd => "tys. USD", _ => $"tys. {wps.FirstOrDefault()?.Currency}" };
        IReadOnlyList<SummaryTile> tiles =
        [
            new SummaryTile("BAC", K(total.Bac) + " " + unit),
            new SummaryTile("BCWP (EV)", K(total.Bcwp), CamResults.Tone(total.Spi) ?? ""),
            new SummaryTile("ACWP", K(total.Acwp)),
            new SummaryTile("CPI", Index(total.Cpi), CamResults.Tone(total.Cpi) ?? ""),
            new SummaryTile("SPI", Index(total.Spi), CamResults.Tone(total.Spi) ?? ""),
            new SummaryTile("EAC", K(total.Eac)),
            new SummaryTile("VAC", Signed(total.Vac), total.Vac is < 0 ? "crit" : "ok"),
            new SummaryTile("TCPI do EAC", Index(total.Tcpi), total.Tcpi is { } t && total.Cpi is { } c && Math.Abs(t - c) > 0.10m ? "crit" : ""),
        ];
        var notes = new List<string> { $"Kwoty w {unit}; wskaźniki z sum (nie średnie); ETC – zatwierdzone estymacje i ręczne ETC w „Harmonogram i budżet”, bez nich – z produkcji." };
        if (scope != CamScope.All)
            notes.Add("BCWS, BCWP i wskaźniki – tylko w zakresie „Razem” (metoda EV robocizny i materiałów osobno – O35).");
        if (wps.Any(w => w.Bcwp is null))
            notes.Add("WP bez danych produkcji nie mają BCWP (metoda EV WP bez harmonogramu – O35).");
        if (skipped > 0)
            notes.Add($"{skipped} WP bez kursu waluty – poza sumą.");
        notes.AddRange(wps.Select(w => w.DataNote).OfType<string>().Distinct());
        return new CamResultsData(rows, tiles, deviations, string.Join(" ", notes));
    }

    // ---------- formularz estymacji WP ----------

    public static string Subtitle(CamWorkPackage wp) =>
        $"{wp.Project} · {wp.Wp} · {(wp.Production ? "produkcyjny (AHD)" : "bez harmonogramu")} · MPK {wp.Mpk ?? "—"} · waluta {wp.Currency ?? "—"}";

    public static string HoursSource(CamWorkPackage wp) => wp.Production
        ? "Propozycja: ETC z AHD (TECH_DO_PON ÷ produktywność IPT + DJK) według planowanego roku poniesienia (R); rok miniony – rok bieżący, operacje bez roku – rozłożone na dni robocze do prognozowanego końca."
        : "Propozycja: BAC godzin − poniesione, rozłożone na dni robocze do prognozowanego końca.";

    public static string MaterialSource(CamWorkPackage wp) => wp.UndeliveredByYear.Count > 0
        ? "Propozycja: części niedostarczone vAPD według roku planowanej dostawy (USD po kursie bieżącym). Materiały spoza vAPD wpisz ręcznie."
        : "Propozycja: BAC materiałów − poniesione, rozłożone do prognozowanego końca.";

    public static string OtherSource(CamWorkPackage wp) => wp.OtherEtc is { } other && other != 0
        ? "Propozycja: ETC OTHER z „Harmonogram i budżet” rozłożone na dni robocze do prognozowanego końca. Inne koszty – poza pracą i materiałami (usługi, podróże, kooperacja)."
        : "Brak propozycji (ETC OTHER puste) – wpisz inne koszty do poniesienia: poza pracą i materiałami (usługi, podróże, kooperacja).";

    public static string OverheadSource(CamWorkPackage wp) => wp.MaterialOverheadEtc is { } overhead && overhead != 0
        ? "Propozycja: ETC MATERIAL OVERHEAD z „Harmonogram i budżet” rozłożone na dni robocze do prognozowanego końca."
        : "Brak propozycji (ETC MATERIAL OVERHEAD puste) – wpisz narzut materiałowy do poniesienia (rodzaj kosztu Materials Overhead).";

    public static string ActualNote(CamWorkPackage wp) =>
        $"W strukturze: start {wp.ActualStart ?? "—"}, koniec {wp.ActualFinish ?? "—"} (wpisane w „Harmonogram i budżet” albo z produkcji). "
        + "Puste pola – bez zmiany; podana data po zatwierdzeniu ETC przez Finanse trafia do struktury (Actual Start / Actual Koniec).";

    public static IReadOnlyList<string> History(IReadOnlyList<CamEstimateEvent> history) =>
        history.Select(h => $"{h.At.LocalDateTime:yyyy-MM-dd HH:mm} · {h.By} · {h.Status}: {h.Summary}" + (h.Comment is null ? "" : $" – {h.Comment}")).ToList();

    /// <summary>Kontekst WP (tylko odczyt): budżet, poniesione, stawki MPK, baseline, plan zleceń AHD, poprzednia zatwierdzona estymacja.</summary>
    public static IReadOnlyList<SummaryTile> Context(CamWorkPackage wp, CamEstimate? lastApproved) =>
    [
        new SummaryTile("BAC godziny", Number(wp.BacHours, 0) + " h"),
        new SummaryTile("Poniesione godziny", wp.ActualHours is { } h ? $"{Number(h, 0)} h" + (wp.BacHours != 0 ? $" ({Number(h / wp.BacHours * 100, 0)}%)" : "") : "—"),
        new SummaryTile("BAC materiały", $"{Number(wp.BacMaterial, 0)} {wp.Currency}"),
        new SummaryTile("Poniesione materiały", $"{Number(wp.AcwpMaterial, 0)} {wp.Currency}"),
        new SummaryTile("Poniesiony narzut materiałowy", $"{Number(wp.AcwpMaterialOverhead, 0)} {wp.Currency}"),
        new SummaryTile("Stawka MPK " + (wp.Mpk ?? "—"), wp.HourRates.Count == 0 ? "brak w „Stawki wydziałów”" : string.Join(" · ", wp.HourRates.OrderBy(r => r.Key).Select(r => $"{r.Key}: {Number(r.Value, 2)}"))),
        new SummaryTile("Baseline", $"{wp.BaselineStart ?? "—"} → {wp.BaselineFinish ?? "—"}"),
        new SummaryTile("Plan zleceń AHD (DATA_PLAN)", $"{wp.PlanStart ?? "—"} → {wp.PlanFinish ?? "—"}"),
        new SummaryTile("Poprzednia zatwierdzona", lastApproved is null ? "—" : string.Join(" · ", new[]
        {
            lastApproved.Has(CamLineKinds.Hours) ? $"{Number(lastApproved.Total(CamLineKinds.Hours), 0)} h" : null,
            lastApproved.Has(CamLineKinds.Material) ? $"{Number(lastApproved.Total(CamLineKinds.Material), 0)} {lastApproved.Currency}" : null,
            lastApproved.Has(CamLineKinds.MaterialOverhead) ? $"narzut {Number(lastApproved.Total(CamLineKinds.MaterialOverhead), 0)} {lastApproved.Currency}" : null,
            lastApproved.Has(CamLineKinds.Other) ? $"inne {Number(lastApproved.Total(CamLineKinds.Other), 0)} {lastApproved.Currency}" : null,
            $"cykl {lastApproved.Cycle}",
        }.OfType<string>())),
    ];

    /// <summary>Wyliczenia formularza z bieżących wartości (invalidValues – w tabeli jest wartość, której nie da się odczytać jako liczby ≥ 0).</summary>
    public static CamEditorCalc Calculate(CamWorkPackage wp, CamEstimate current, bool invalidValues)
    {
        var costs = current.Of(CamLineKinds.Hours).Select(line =>
        {
            var rate = CamEstimates.Rate(wp, line.Year);
            return new CamYearCost(line.Year, rate is null ? "brak" : Number(rate.Value, 2) + (rate.FromYear is { } y ? $" (z {y})" : ""),
                rate?.FromYear is not null || rate is null, rate is null ? "—" : Number(line.Value * rate.Value, 0));
        }).ToList();
        var summary = CamEstimates.Summary(wp, current);
        // Część CAM-a (estymacja dzielona) – kafelki jego rodzajów kosztu; EAC WP z bieżącym ETC pozostałych rodzajów (CamEstimates.Summary).
        var tiles = new List<SummaryTile>();
        if (wp.Has(CamLineKinds.Hours))
        {
            tiles.Add(new SummaryTile("ETC godziny", Number(summary.EtcHours, 0) + " h"));
            tiles.Add(new SummaryTile("ETC robocizna", summary.LaborCost is { } labor ? $"{Number(labor, 0)} {wp.Currency}" : $"brak stawki: {string.Join(", ", summary.MissingRates)}",
                summary.LaborCost is null ? "warn" : ""));
        }
        if (wp.Has(CamLineKinds.Material))
            tiles.Add(new SummaryTile("ETC materiały", $"{Number(summary.Material, 0)} {wp.Currency}"));
        if (wp.Has(CamLineKinds.MaterialOverhead) && (wp.Kinds is not null || summary.MaterialOverhead != 0 || wp.MaterialOverheadEtc is { } overhead && overhead != 0))
            tiles.Add(new SummaryTile("ETC narzut materiałowy", $"{Number(summary.MaterialOverhead, 0)} {wp.Currency}"));
        if (wp.Has(CamLineKinds.Other) && (wp.Kinds is not null || summary.Other != 0 || wp.OtherEtc is { } other && other != 0))
            tiles.Add(new SummaryTile("ETC inne koszty", $"{Number(summary.Other, 0)} {wp.Currency}"));
        tiles.Add(new SummaryTile(wp.Kinds is null ? "EAC WP (poniesione + ETC)" : "EAC WP (poniesione + ETC, pozostałe rodzaje – bieżące)",
            summary.Eac is { } eac ? $"{Number(eac, 0)} {wp.Currency}" : "—"));
        tiles.Add(new SummaryTile($"Wobec BAC {Number(wp.Bac, 0)}", summary.Vac is { } vac ? $"{(vac > 0 ? "+" : "")}{Number(vac, 0)} {wp.Currency}" : "—",
            summary.Vac is < 0 ? "crit" : "ok"));
        var shifted = CamEstimates.ShiftedFinish(wp, current);
        var errors = CamEstimates.Validate(wp, current).ToList();
        if (invalidValues)
            errors.Insert(0, "popraw wartości oznaczone w tabeli");
        return new CamEditorCalc(costs, tiles,
            shifted ? $"Koniec po baseline ({wp.BaselineFinish}) – podaj przyczynę w uzasadnieniu." : "Prognoza zgodna z baseline albo wcześniejsza.",
            shifted,
            CamEstimates.Changed(wp, current) ? "Uzasadnienie (opcjonalne; są zmiany względem propozycji – opis pomoże Finansom)" : "Uzasadnienie (opcjonalne)",
            errors.Count == 0 ? "" : "Do wysłania brakuje: " + string.Join("; ", errors) + ".");
    }

    public static string Number(decimal value, int decimals) => PolishNumber.ToDisplay(Math.Round(value, decimals), decimals);
}
