using PzlEv.Modules.Cam.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.Cam.Services;

/// <summary>Stawka godziny roku: wartość (waluta programu) i rok stawki, gdy pochodzi z innego roku (brak stawki na ten rok).</summary>
public sealed record CamRate(decimal Value, int? FromYear);

/// <summary>
/// Co trafia do Finansów: ETC godzin, koszt robocizny (godziny × stawka MPK roku), ETC materiałów, ETC narzutu materiałowego, ETC innych kosztów, EAC = ACWP + ETC
/// (rodzaj kosztu innego CAM-a – bieżące ETC ze struktury), VAC względem BAC; IEAC (CPI), IEAC (CPI × SPI), TCPI do EAC (null – brak danych
/// EV); MissingRates – lata bez stawki.
/// </summary>
public sealed record CamSummary(decimal EtcHours, decimal? LaborCost, decimal Material, decimal? Eac, decimal? Vac, decimal? Cpi, decimal? Spi,
    decimal? IeacCpi, decimal? IeacComposite, decimal? Tcpi, IReadOnlyList<int> MissingRates, decimal Other = 0,
    decimal MaterialOverhead = 0)
{
    /// <summary>TCPI różni się od CPI o więcej niż 0,10 – EAC mało wiarygodny (do uzasadnienia).</summary>
    public bool TcpiGap => Tcpi is { } t && Cpi is { } c && Math.Abs(t - c) > 0.10m;
}

/// <summary>
/// Estymacja WP (docs/funkcjonalnosc.md, moduł CAM; tasks/F11.2) – bez bazy i interfejsu: propozycje systemu w latach,
/// stawki według roku, wyliczenia dla Finansów i kontrola wiarygodności EAC, walidacja przed wysłaniem.
/// </summary>
public static class CamEstimates
{
    /// <summary>Minimalna długość uwagi Finansów (zwrot, ponowne otwarcie).</summary>
    public const int JustificationLength = 10;

    /// <summary>
    /// Kwota rozłożona liniowo na dni robocze pn–pt od from do to (włącznie) według lat; to przed from albo brak dni roboczych –
    /// całość w roku from. Zaokrąglenie do decimals miejsc, reszta w ostatnim roku (suma = total).
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> Split(decimal total, DateOnly from, DateOnly to, int decimals)
    {
        var all = WorkingDays.Between(from, to);
        if (total == 0)
            return new Dictionary<int, decimal>();
        if (to < from || all == 0)
            return new Dictionary<int, decimal> { [from.Year] = Math.Round(total, decimals) };
        var result = new Dictionary<int, decimal>();
        var rest = total;
        for (var year = from.Year; year <= to.Year; year++)
        {
            var start = year == from.Year ? from : new DateOnly(year, 1, 1);
            var end = year == to.Year ? to : new DateOnly(year, 12, 31);
            var value = year == to.Year ? rest : Math.Round(total * WorkingDays.Between(start, end) / all, decimals);
            rest -= value;
            if (value != 0)
                result[year] = Math.Round(value, decimals);
        }
        return result;
    }

    /// <summary>Start WP: ostatnio wpisana prognoza (Forecast Start), bez niej najwcześniejsza DATA_PLAN zleceń, potem baseline.</summary>
    public static DateOnly? Start(CamWorkPackage wp) => Date(wp.ForecastStart) ?? Date(wp.PlanStart) ?? Date(wp.BaselineStart);

    /// <summary>Koniec WP do rozkładu: ostatnio wpisana prognoza (Forecast Koniec), bez niej najpóźniejsza DATA_PLAN zleceń, potem baseline; null – brak dat.</summary>
    public static DateOnly? Finish(CamWorkPackage wp) => Date(wp.ForecastFinish) ?? Date(wp.PlanFinish) ?? Date(wp.BaselineFinish);

    /// <summary>
    /// Propozycja godzin w latach: WP produkcyjny – ETC z AHD (TECH_DO_PON ÷ produktywność IPT + DJK) według planowanego roku
    /// poniesienia (vAHDD R; rok miniony – rok bieżący; operacje bez roku – rozkład jak niżej); bez produkcji – BAC godzin − godziny
    /// poniesione (nie mniej niż 0) rozłożone na dni robocze od daty stanu do końca WP. Pełne godziny.
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> HoursProposal(CamWorkPackage wp, DateOnly today)
    {
        if (wp.Production && wp.ProductionEtcByYear is { Count: > 0 } byYear)
        {
            var withoutYear = Split(byYear.GetValueOrDefault(0), today, Finish(wp) ?? today, 0);
            return byYear.Where(x => x.Key != 0).Select(x => (Year: Math.Max(x.Key, today.Year), x.Value)).Concat(withoutYear.Select(x => (Year: x.Key, x.Value)))
                .GroupBy(x => x.Year).Select(g => (g.Key, Value: Math.Round(g.Sum(x => x.Value), 0))).Where(x => x.Value != 0)
                .ToDictionary(x => x.Key, x => x.Value);
        }
        var total = wp.Production ? wp.ProductionEtcHours ?? 0 : Math.Max(0, wp.BacHours - (wp.ActualHours ?? 0));
        return Split(total, today, Finish(wp) ?? today, 0);
    }

    /// <summary>
    /// Propozycja materiałów w latach (waluta programu): części niedostarczone vAPD według roku planowanej dostawy (bez daty albo
    /// rok miniony – rok bieżący); bez danych vAPD – BAC materiałów − materiały poniesione (ACWP rodzaju Materials), rozłożone jak godziny.
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> MaterialProposal(CamWorkPackage wp, DateOnly today)
    {
        if (wp.UndeliveredByYear.Count > 0)
            return wp.UndeliveredByYear.GroupBy(x => Math.Max(x.Key, today.Year))
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Value), 2));
        var rest = Math.Max(0, wp.BacMaterial - wp.AcwpMaterial);
        return Split(rest, today, Finish(wp) ?? today, 2);
    }

    /// <summary>
    /// Propozycja innych kosztów w latach (waluta programu): ETC OTHER z „Harmonogram i budżet” rozłożone na dni robocze od daty stanu do
    /// końca WP; bez wpisu – brak propozycji.
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> OtherProposal(CamWorkPackage wp, DateOnly today) =>
        Split(wp.OtherEtc ?? 0, today, Finish(wp) ?? today, 2);

    /// <summary>
    /// Propozycja narzutu materiałowego w latach (waluta programu): ETC MATERIAL OVERHEAD z „Harmonogram i budżet” rozłożone na dni robocze
    /// od daty stanu do końca WP; bez wpisu – brak propozycji.
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> MaterialOverheadProposal(CamWorkPackage wp, DateOnly today) =>
        Split(wp.MaterialOverheadEtc ?? 0, today, Finish(wp) ?? today, 2);

    /// <summary>
    /// Nowa estymacja w cyklu z propozycji systemu (wartość CAM = propozycja; daty – Start / Finish, tylko część CAM-a głównego): wiersze
    /// rodzajów kosztu części CAM-a (CamWorkPackage.Parts), lata od bieżącego do końca WP i lat z propozycjami.
    /// </summary>
    public static CamEstimate New(CamWorkPackage wp, string cycle, DateOnly today)
    {
        var proposals = wp.Parts.ToDictionary(k => k, k => k switch
        {
            CamLineKinds.Hours => HoursProposal(wp, today),
            CamLineKinds.Material => MaterialProposal(wp, today),
            CamLineKinds.MaterialOverhead => MaterialOverheadProposal(wp, today),
            _ => OtherProposal(wp, today),
        });
        var last = new[] { (Finish(wp) ?? today).Year, today.Year }.Concat(proposals.Values.SelectMany(p => p.Keys)).Max();
        var lines = new List<CamEstimateLine>();
        for (var year = today.Year; year <= last; year++)
        {
            foreach (var (kind, proposal) in proposals)
                lines.Add(new CamEstimateLine(kind, year, proposal.GetValueOrDefault(year), proposal.GetValueOrDefault(year)));
        }
        return new CamEstimate(null, wp.Project, wp.Wp, cycle, wp.Cam, CamStatuses.ToDo, wp.Main ? Start(wp) : null,
            wp.Main ? Finish(wp) : null, wp.Currency, null, null, [.. lines.OrderBy(l => l.Kind).ThenBy(l => l.Year)]);
    }

    /// <summary>
    /// Estymacja cyklu tygodniowego od ostatnio zatwierdzonej (fresh – nowa z propozycji): wartości CAM lat od bieżącego z zatwierdzonej
    /// (propozycje systemu bez zmian; rok spoza propozycji – bez propozycji), prognozowane daty i uzasadnienie z zatwierdzonej.
    /// </summary>
    public static CamEstimate Continue(CamEstimate fresh, CamEstimate last, DateOnly today)
    {
        // Rodzaje kosztu części – jak w nowej estymacji (zmiana CAM-a rodzaju od poprzedniego cyklu – bez wartości innego rodzaju).
        var kinds = fresh.Lines.Select(l => l.Kind).ToHashSet();
        var approved = last.Lines.Where(l => l.Year >= today.Year && kinds.Contains(l.Kind)).ToDictionary(l => (l.Kind, l.Year), l => l.Value);
        var lines = fresh.Lines.Select(l => approved.TryGetValue((l.Kind, l.Year), out var value) ? l with { Value = value } : l with { Value = 0 }).ToList();
        lines.AddRange(approved.Where(a => !lines.Any(l => (l.Kind, l.Year) == a.Key)).Select(a => new CamEstimateLine(a.Key.Kind, a.Key.Year, null, a.Value)));
        return fresh with
        {
            Lines = [.. lines.OrderBy(l => l.Kind).ThenBy(l => l.Year)],
            ForecastStart = fresh.ForecastStart is null ? null : last.ForecastStart ?? fresh.ForecastStart,
            ForecastFinish = fresh.ForecastFinish is null ? null : last.ForecastFinish ?? fresh.ForecastFinish,
            Justification = last.Justification,
        };
    }

    /// <summary>
    /// Wiadomość do CAM-a o zaległych estymacjach programu w cyklu: temat (program, cykl, termin) i treść – lista WP ze statusem, uwagi
    /// finansisty do zwróconych, gdzie uzupełnić (PZL-EV, moduł CAM → Estymacje).
    /// </summary>
    public static (string Subject, string Body) Notification(string project, CamCycle cycle, CamPerson cam, IReadOnlyList<CamReviewItem> items)
    {
        var deadline = cycle.Deadline is { } d ? $"do {d:yyyy-MM-dd}" : "jak najszybciej";
        var kind = cycle.Weekly ? $"tydzień {cycle.Period}" : $"okres {cycle.Period}";
        var lines = items.Select(i => $"- {i.Wp} {i.Name}{(i.Part is { } part ? $" (Twoja część: {part})" : "")}: {i.Status.ToLowerInvariant()}" +
            (i.Status == CamStatuses.Returned && i.ReviewNote is { } note ? $" – uwaga finansisty: {note}" : ""));
        var body = $"Dzień dobry,{Environment.NewLine}{Environment.NewLine}" +
                   $"w programie {project} czekają estymacje CAM ({kind}) – prosimy o uzupełnienie i wysłanie {deadline}:{Environment.NewLine}" +
                   string.Join(Environment.NewLine, lines) + Environment.NewLine + Environment.NewLine +
                   $"Estymacje: PZL-EV → moduł CAM → Estymacje (CAM: {cam.Label}).{Environment.NewLine}{Environment.NewLine}Wiadomość wysłana automatycznie z przebiegu PZL-EV.";
        return ($"PZL-EV: estymacje CAM {project} – {kind}, termin {(cycle.Deadline is { } t ? t.ToString("yyyy-MM-dd") : "—")}", body);
    }

    /// <summary>Stawka godziny roku: stawka tego roku, a bez niej ostatnia wcześniejsza (FromYear – jej rok); brak – null.</summary>
    public static CamRate? Rate(CamWorkPackage wp, int year)
    {
        if (wp.HourRates.TryGetValue(year, out var rate))
            return new CamRate(rate, null);
        var earlier = wp.HourRates.Keys.Where(y => y < year).DefaultIfEmpty().Max();
        return earlier == 0 ? null : new CamRate(wp.HourRates[earlier], earlier);
    }

    /// <summary>Wyliczenia estymacji dla Finansów i kontrola wiarygodności EAC (docs/ev-obliczenia.md, rozdz. 3).</summary>
    public static CamSummary Summary(CamWorkPackage wp, CamEstimate estimate)
    {
        var missing = new List<int>();
        decimal labor = 0;
        foreach (var line in estimate.Of(CamLineKinds.Hours).Where(l => l.Value != 0))
        {
            if (Rate(wp, line.Year) is { } rate)
                labor += line.Value * rate.Value;
            else
                missing.Add(line.Year);
        }
        // Rodzaj kosztu innego CAM-a (estymacja dzielona) – bieżące ETC ze struktury (robocizna: ETC Cost − materiały − narzut − inne).
        decimal? laborCost = !estimate.Has(CamLineKinds.Hours) ? wp.EtcCost - (wp.MaterialEtc ?? 0) - (wp.MaterialOverheadEtc ?? 0) - (wp.OtherEtc ?? 0)
            : missing.Count == 0 ? labor : null;
        var material = estimate.Total(CamLineKinds.Material);
        var other = estimate.Total(CamLineKinds.Other);
        var materialEac = estimate.Has(CamLineKinds.Material) ? material : wp.MaterialEtc ?? 0;
        var otherEac = estimate.Has(CamLineKinds.Other) ? other : wp.OtherEtc ?? 0;
        var overhead = estimate.Total(CamLineKinds.MaterialOverhead);
        var overheadEac = estimate.Has(CamLineKinds.MaterialOverhead) ? overhead : wp.MaterialOverheadEtc ?? 0;
        var eac = laborCost is { } l ? wp.Acwp + l + materialEac + overheadEac + otherEac : (decimal?)null;
        var cpi = Ratio(wp.Bcwp, wp.Acwp);
        var spi = Ratio(wp.Bcwp, wp.Bcws);
        var ieacCpi = cpi is { } c && c != 0 && wp.Bcwp is { } ev ? wp.Acwp + (wp.Bac - ev) / c : (decimal?)null;
        var ieacComposite = cpi is { } c2 && spi is { } s && c2 * s != 0 && wp.Bcwp is { } ev2 ? wp.Acwp + (wp.Bac - ev2) / (c2 * s) : (decimal?)null;
        var tcpi = eac is { } e && e - wp.Acwp != 0 && wp.Bcwp is { } ev3 ? (wp.Bac - ev3) / (e - wp.Acwp) : (decimal?)null;
        return new CamSummary(estimate.Total(CamLineKinds.Hours), laborCost, material, eac, eac is { } e2 ? wp.Bac - e2 : null, cpi, spi,
            ieacCpi, ieacComposite, tcpi, missing, other, overhead);
    }

    /// <summary>Estymacja różni się od propozycji systemu (wartość ≠ propozycja w którymkolwiek roku) albo koniec jest po baseline.</summary>
    public static bool Changed(CamWorkPackage wp, CamEstimate estimate) =>
        estimate.Lines.Any(l => l.Value != (l.Proposal ?? 0)) || ShiftedFinish(wp, estimate);

    /// <summary>Prognozowany koniec po końcu baseline.</summary>
    public static bool ShiftedFinish(CamWorkPackage wp, CamEstimate estimate) =>
        estimate.ForecastFinish is { } finish && Date(wp.BaselineFinish) is { } baseline && finish > baseline;

    /// <summary>
    /// Błędy blokujące wysłanie: ujemne wartości, godziny albo materiały w roku po prognozowanym końcu, prognozowany albo rzeczywisty koniec
    /// przed startem. Uzasadnienie – opcjonalne. Pusta lista – można wysłać.
    /// </summary>
    public static IReadOnlyList<string> Validate(CamWorkPackage wp, CamEstimate estimate)
    {
        var errors = new List<string>();
        if (estimate.Lines.Any(l => l.Value < 0))
            errors.Add("wartości nie mogą być ujemne");
        if (estimate.ForecastStart is { } start && estimate.ForecastFinish is { } end && end < start)
            errors.Add("prognozowany koniec przed startem");
        if (estimate.ForecastFinish is { } finish && estimate.Lines.Where(l => l.Value > 0 && l.Year > finish.Year).Select(l => l.Year).Distinct().ToList() is { Count: > 0 } late)
            errors.Add($"godziny albo materiały w roku po prognozowanym końcu ({string.Join(", ", late)})");
        if (estimate.ActualStart is { } realStart && estimate.ActualFinish is { } realFinish && realFinish < realStart)
            errors.Add("rzeczywisty koniec przed rzeczywistym startem");
        return errors;
    }

    /// <summary>Opis zmian do historii: suma godzin i materiałów, prognoza końca, daty rzeczywiste – względem poprzedniej wersji (null – nowa).</summary>
    public static string Describe(CamEstimate estimate, CamEstimate? previous)
    {
        static string N(decimal v) => Math.Round(v, 0).ToString("#,0", System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));
        var parts = new List<string>();
        var hours = estimate.Total(CamLineKinds.Hours);
        var material = estimate.Total(CamLineKinds.Material);
        var other = estimate.Total(CamLineKinds.Other);
        var overhead = estimate.Total(CamLineKinds.MaterialOverhead);
        if (estimate.Has(CamLineKinds.Hours) && (previous is null || previous.Total(CamLineKinds.Hours) != hours))
            parts.Add(previous is null ? $"ETC {N(hours)} h" : $"ETC {N(previous.Total(CamLineKinds.Hours))} → {N(hours)} h");
        if (estimate.Has(CamLineKinds.Material) && (previous is null || previous.Total(CamLineKinds.Material) != material))
            parts.Add(previous is null ? $"materiały {N(material)} {estimate.Currency}" : $"materiały {N(previous.Total(CamLineKinds.Material))} → {N(material)} {estimate.Currency}");
        if (estimate.Has(CamLineKinds.MaterialOverhead) && (previous is null || previous.Total(CamLineKinds.MaterialOverhead) != overhead))
            parts.Add(previous is null ? $"narzut materiałowy {N(overhead)} {estimate.Currency}"
                : $"narzut materiałowy {N(previous.Total(CamLineKinds.MaterialOverhead))} → {N(overhead)} {estimate.Currency}");
        if (estimate.Has(CamLineKinds.Other) && (previous is null || previous.Total(CamLineKinds.Other) != other))
            parts.Add(previous is null ? $"inne koszty {N(other)} {estimate.Currency}" : $"inne koszty {N(previous.Total(CamLineKinds.Other))} → {N(other)} {estimate.Currency}");
        if (previous is not null && previous.ForecastFinish != estimate.ForecastFinish)
            parts.Add($"koniec {Text(previous.ForecastFinish)} → {Text(estimate.ForecastFinish)}");
        if (previous is null ? estimate.ActualStart is not null : previous.ActualStart != estimate.ActualStart)
            parts.Add($"rzeczywisty start {Text(estimate.ActualStart)}");
        if (previous is null ? estimate.ActualFinish is not null : previous.ActualFinish != estimate.ActualFinish)
            parts.Add($"rzeczywisty koniec {Text(estimate.ActualFinish)}");
        return parts.Count == 0 ? "bez zmian wartości" : string.Join(" · ", parts);
    }

    /// <summary>
    /// Czego brakuje do wysłania (lista zadań) – według części CAM-a: daty (CAM główny), godziny, materiały (gdy WP ma materiały albo CAM
    /// estymuje tylko część rodzajów), narzut materiałowy (gdy WP ma ETC MATERIAL OVERHEAD albo narzut poniesiony, albo CAM estymuje tylko część
    /// rodzajów), inne koszty (gdy WP ma ETC OTHER albo inne koszty poniesione, albo CAM estymuje tylko część rodzajów).
    /// </summary>
    public static IReadOnlyList<(string Item, bool Done)> Checklist(CamWorkPackage wp, CamEstimate estimate)
    {
        var saved = estimate.EstimateId is not null;
        var split = wp.Kinds is not null;
        var items = new List<(string, bool)>();
        if (wp.Main)
            items.Add(("Daty", saved && estimate.ForecastFinish is not null));
        if (wp.Has(CamLineKinds.Hours))
            items.Add(("Godziny", saved));
        if (wp.Has(CamLineKinds.Material) && (split || wp.BacMaterial != 0 || wp.AcwpMaterial != 0 || wp.UndeliveredByYear.Count > 0))
            items.Add(("Materiały", saved));
        if (wp.Has(CamLineKinds.MaterialOverhead) && (split || wp.MaterialOverheadEtc is { } v && v != 0 || wp.AcwpMaterialOverhead != 0))
            items.Add(("Narzut materiałowy", saved));
        if (wp.Has(CamLineKinds.Other) && (split || wp.OtherEtc is { } o && o != 0 || wp.Acwp - wp.AcwpLabor - wp.AcwpMaterial - wp.AcwpMaterialOverhead != 0))
            items.Add(("Inne koszty", saved));
        return items;
    }

    private static decimal? Ratio(decimal? a, decimal? b) => a is { } x && b is { } y && y != 0 ? x / y : null;

    private static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;

    private static string Text(DateOnly? date) => date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "—";
}
