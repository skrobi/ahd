using PzlEv.Modules.Cam.Data;
using PzlEv.Modules.Cam.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Mail;

namespace PzlEv.Modules.Cam.Services;

/// <summary>WP na liście zadań cyklu: dane WP, estymacja (zapisana albo nowa z propozycji) i czego brakuje do wysłania.</summary>
public sealed record CamWorkItem(CamWorkPackage Wp, CamEstimate Estimate, IReadOnlyList<(string Item, bool Done)> Checklist);

/// <summary>Wynik operacji na estymacji: powodzenie, komunikat, zapisana estymacja, błędy walidacji.</summary>
public sealed record CamOutcome(bool Ok, string Message, CamEstimate? Estimate = null, IReadOnlyList<string>? Errors = null);

/// <summary>
/// Moduł CAM (docs/funkcjonalnosc.md; tasks/F11.2–F11.4): lista zadań cyklu, szkic i wysyłka estymacji (walidacja CamEstimates),
/// zatwierdzenie – „Harmonogram i budżet” programu przez kontrakt ICamWorkPackages – albo zwrot z uwagą; historia i dziennik.
/// </summary>
public sealed class CamService(ICamStore store, Func<ICamWorkPackages?> packages, AppServices services, IMailSender? mail = null,
    Func<IRunLauncher?>? runs = null)
{
    private const string Area = "CAM";

    private DateOnly Today => DateOnly.FromDateTime(services.Clock.Now.LocalDateTime);

    /// <summary>Moduł Projekty niedostępny – brak WP (komunikat na ekranie).</summary>
    public bool Available => packages() is not null;

    /// <summary>Cykl dnia stanu; poza kalendarzem okresów – miesiąc kalendarzowy bez terminu.</summary>
    public CamCycle Cycle(bool weekly = false) => Cycle(Today, weekly);

    /// <summary>Cykl dnia (miesięczny albo tygodniowy); poza kalendarzem okresów – miesiąc kalendarzowy bez terminu.</summary>
    public CamCycle Cycle(DateOnly day, bool weekly = false) =>
        store.Cycle(day, weekly) ?? new CamCycle(day.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), null);

    /// <summary>Cykl kodu RRRR-MM albo RRRR-Tnn (okres albo tydzień przebiegu) z terminem z kalendarza okresów.</summary>
    public CamCycle CycleOf(string code) => new(code, store.Deadline(code));

    public IReadOnlyList<CamPerson> Cams() => packages()?.Cams() ?? [];

    /// <summary>WP CAM-a ze struktur programów; refresh – koszty i produkcja programów od nowa (inaczej – zapamiętane z wcześniejszego odczytu).</summary>
    public IReadOnlyList<CamWorkPackage> WorkPackages(string cam, bool refresh = false) => packages()?.WorkPackages(cam, refresh) ?? [];

    /// <summary>Szybka lista WP CAM-a: programy bez kosztów i produkcji w pamięci – Pending (doczytanie ProgramWorkPackages).</summary>
    public (IReadOnlyList<CamWorkPackage> Wps, IReadOnlyList<string> Pending) QuickWorkPackages(string cam, bool refresh = false) =>
        packages()?.QuickWorkPackages(cam, refresh) ?? (Array.Empty<CamWorkPackage>(), Array.Empty<string>());

    /// <summary>WP CAM-a w jednym programie z kosztami i produkcją; refresh – od nowa.</summary>
    public IReadOnlyList<CamWorkPackage> ProgramWorkPackages(string cam, string project, bool refresh = false) =>
        packages()?.ProgramWorkPackages(cam, project, refresh) ?? [];

    /// <summary>
    /// Lista zadań w cyklu z kalendarza: wszystkie WP CAM-a, program miesięczny – monthly, tygodniowy – weekly (Worklist z cyklami programów).
    /// </summary>
    public IReadOnlyList<CamWorkItem> Worklist(IReadOnlyList<CamWorkPackage> wps, CamCycle monthly, CamCycle? weekly = null)
    {
        weekly ??= wps.Any(w => w.WeeklyCycle) ? Cycle(true) : null;
        var cycles = wps.Select(w => w.Project).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => p, p => wps.First(w => string.Equals(w.Project, p, StringComparison.OrdinalIgnoreCase)).WeeklyCycle ? weekly! : monthly,
                StringComparer.OrdinalIgnoreCase);
        return Worklist(wps, cycles);
    }

    /// <summary>
    /// Cykle estymacji otwarte dla CAM-ów (program → cykl): przebieg programu doszedł do etapu ETC (IRunLauncher.CamOpenCycles) – cykl tego
    /// przebiegu; null – bez modułu Przebiegi.
    /// </summary>
    public IReadOnlyDictionary<string, CamCycle>? RunCycles() =>
        runs?.Invoke() is { } launcher
            ? launcher.CamOpenCycles().ToDictionary(c => c.Key, c => CycleOf(c.Value), StringComparer.OrdinalIgnoreCase)
            : null;

    /// <summary>Cykle programów wps na liście zadań: z przebiegów (RunCycles), a bez modułu Przebiegi – z kalendarza (miesięczny albo tygodniowy).</summary>
    public IReadOnlyDictionary<string, CamCycle> OpenCycles(IEnumerable<CamWorkPackage> wps)
    {
        if (RunCycles() is { } cycles)
            return cycles;
        var calendar = new Dictionary<string, CamCycle>(StringComparer.OrdinalIgnoreCase);
        CamCycle? monthly = null, weekly = null;
        foreach (var wp in wps)
            calendar.TryAdd(wp.Project, wp.WeeklyCycle ? (weekly ??= Cycle(true)) : (monthly ??= Cycle()));
        return calendar;
    }

    /// <summary>
    /// Lista zadań: WP CAM-a z programów z otwartym cyklem (cycles – program → cykl przebiegu, OpenCycles) z estymacją tego cyklu; WP innych
    /// programów – pominięte (przebieg nie doszedł do etapu ETC); bez zapisanej – nowa z propozycji, w cyklu tygodniowym od ostatnio zatwierdzonej
    /// (CamEstimates.Continue); od wymagających działania.
    /// </summary>
    public IReadOnlyList<CamWorkItem> Worklist(IReadOnlyList<CamWorkPackage> wps, IReadOnlyDictionary<string, CamCycle> cycles)
    {
        wps = [.. wps.Where(w => cycles.ContainsKey(w.Project))];
        var saved = wps.Select(w => cycles[w.Project].Period).Distinct()
            .SelectMany(c => store.Estimates(c)).ToDictionary(e => (e.Project.ToUpperInvariant(), e.Wp.ToUpperInvariant(), e.Cycle, e.Cam.ToUpperInvariant()));
        return wps.Select(wp =>
            {
                var cycle = cycles[wp.Project];
                var estimate = saved.GetValueOrDefault((wp.Project.ToUpperInvariant(), wp.Wp.ToUpperInvariant(), cycle.Period, wp.Cam.ToUpperInvariant())) is { } stored
                    ? Complete(wp, stored)
                    : Fresh(wp, cycle);
                return new CamWorkItem(wp, estimate, CamEstimates.Checklist(wp, estimate));
            })
            .OrderBy(i => CamStatuses.Order(i.Estimate.Status)).ThenBy(i => i.Wp.Project, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Wp.Wp, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Nowa estymacja cyklu: z propozycji systemu, w cyklu tygodniowym – od ostatnio zatwierdzonej (wartości, daty, uzasadnienie).</summary>
    private CamEstimate Fresh(CamWorkPackage wp, CamCycle cycle)
    {
        var fresh = CamEstimates.New(wp, cycle.Period, Today);
        return cycle.Weekly && store.LastApproved(wp.Project, wp.Wp, cycle.Period, wp.Cam) is { } last ? CamEstimates.Continue(fresh, last, Today) : fresh;
    }

    /// <summary>
    /// Estymacja do edycji bez wierszy rodzaju części CAM-a (np. szkic sprzed nowego rodzaju kosztu albo zmiana CAM-ów rodzajów) – wiersze
    /// brakujących rodzajów z propozycji systemu; wysłana i zatwierdzona – bez zmian.
    /// </summary>
    private CamEstimate Complete(CamWorkPackage wp, CamEstimate estimate)
    {
        if (!CamStatuses.Editable(estimate.Status) || wp.Parts.All(estimate.Has))
            return estimate;
        var missing = CamEstimates.New(wp, estimate.Cycle, Today).Lines.Where(l => !estimate.Has(l.Kind));
        return estimate with { Lines = [.. estimate.Lines.Concat(missing).OrderBy(l => l.Kind).ThenBy(l => l.Year)] };
    }

    /// <summary>Zadania WP ze struktury programu (docs/performance-objectives.md, rozdz. 4.2b) – do odhaczania w formularzu estymacji.</summary>
    public IReadOnlyList<CamTask> Tasks(CamWorkPackage wp) => packages()?.Tasks(wp.Project, wp.Wp) ?? [];

    /// <summary>
    /// Postęp zadań WP od CAM-a (% Complete, daty rzeczywiste) – niezależnie od statusu estymacji; zapis w strukturze programu (kontrakt
    /// ICamWorkPackages, nowe wersje zadań, dziennik programu). Bez wpływu na estymację, EVM i przebieg.
    /// </summary>
    public CamOutcome SaveTasks(CamWorkPackage wp, IReadOnlyList<CamTaskProgress> progress)
    {
        if (packages() is not { } source)
            return new CamOutcome(false, "Moduł Projekty niedostępny – nie zapisano postępu zadań.");
        if (progress.Count == 0)
            return new CamOutcome(true, "Brak zmian w zadaniach.");
        return source.SaveTaskProgress(wp.Project, wp.Wp, progress) is { } error
            ? new CamOutcome(false, $"Nie zapisano postępu zadań: {error}")
            : new CamOutcome(true, $"Zapisano postęp zadań WP {wp.Wp}.");
    }

    /// <summary>
    /// Zapis szkicu (submit false) albo wysyłka do zatwierdzenia (walidacja CamEstimates.Validate); estymacja wysłana lub zatwierdzona – bez zmian.
    /// Część CAM-a: tylko wiersze jego rodzajów kosztu, daty – tylko CAM główny WP.
    /// </summary>
    public CamOutcome Save(CamWorkPackage wp, CamEstimate estimate, bool submit)
    {
        estimate = estimate with { Lines = [.. estimate.Lines.Where(l => wp.Has(l.Kind))] };
        if (!wp.Main)
            estimate = estimate with { ForecastStart = null, ForecastFinish = null, ActualStart = null, ActualFinish = null };
        if (!CamStatuses.Editable(estimate.Status))
            return new CamOutcome(false, $"Estymacja jest {estimate.Status.ToLowerInvariant()} – edycja zablokowana do decyzji analityka.");
        if (submit && CamEstimates.Validate(wp, estimate) is { Count: > 0 } errors)
            return new CamOutcome(false, $"Nie wysłano – uzupełnij: {string.Join("; ", errors)}.", Errors: errors);
        var now = services.Clock.Now;
        var user = services.User.Account;
        var status = submit ? CamStatuses.Sent : CamStatuses.Draft;
        var previous = estimate.EstimateId is null ? null : store.Estimate(estimate.Project, estimate.Wp, estimate.Cycle, estimate.Cam);
        var next = estimate with
        {
            Status = status, Currency = wp.Currency ?? estimate.Currency,
            SubmittedAt = submit ? now : estimate.SubmittedAt, SubmittedBy = submit ? user : estimate.SubmittedBy,
        };
        try
        {
            var summary = CamEstimates.Describe(next, previous);
            var saved = store.Save(next, new CamEstimateEvent(now, user, status, summary, next.Justification));
            if (submit)
                services.Journal.Add(Area, $"Estymacja WP {wp.Wp} ({wp.Project}, cykl {estimate.Cycle}) wysłana do zatwierdzenia: {summary}", wp.Project);
            return new CamOutcome(true, submit ? $"Wysłano do zatwierdzenia ({now.LocalDateTime:yyyy-MM-dd HH:mm})." : $"Szkic zapisany ({now.LocalDateTime:HH:mm}).", saved);
        }
        catch (CamConflictException ex)
        {
            return new CamOutcome(false, ex.Message);
        }
    }

    /// <summary>Estymacje cyklu czekające na analityka (wszyscy CAM-owie).</summary>
    public IReadOnlyList<CamEstimate> Pending(CamCycle cycle) =>
        store.Estimates(cycle.Period).Where(e => e.Status == CamStatuses.Sent).OrderBy(e => e.SubmittedAt).ToList();

    /// <summary>
    /// Zatwierdzenie: „Harmonogram i budżet” programu (rodzaje kosztu części CAM-a: ETC HOURS, ETC MATERIAL, ETC MATERIAL OVERHEAD, ETC OTHER; daty – część
    /// CAM-a głównego: Forecast Start / Koniec, Actual Start / Koniec – ICamWorkPackages.ApplyEstimate),
    /// potem status Zatwierdzona i historia; błąd zapisu słownika – estymacja zostaje wysłana. Estymacja zmieniona od wczytania
    /// (np. zwrócona i wysłana ponownie) – odmowa przed zapisem słownika, żeby do struktury nie trafiły nieaktualne wartości.
    /// </summary>
    public CamOutcome Approve(CamEstimate estimate)
    {
        if (estimate.Status != CamStatuses.Sent)
            return new CamOutcome(false, "Zatwierdzić można tylko estymację wysłaną przez CAM-a.");
        if (Changed(estimate, CamStatuses.Sent))
            return new CamOutcome(false, $"Estymację WP {estimate.Wp} zmieniono w międzyczasie – odśwież listę i sprawdź ją ponownie.");
        if (packages() is null)
            return new CamOutcome(false, "Moduł Projekty niedostępny – nie można zapisać estymacji w „Harmonogram i budżet”.");
        var (error, applied) = Apply(estimate);
        return error is not null ? new CamOutcome(false, $"Nie zatwierdzono – {error}")
            : Review(estimate, CamStatuses.Approved, null, $"zatwierdzona – „Harmonogram i budżet”: {applied}");
    }

    /// <summary>
    /// „Popraw i zatwierdź” Finansów: estymacja wysłana albo zatwierdzona z wartościami lat poprawionymi przez finansistę (tylko lata
    /// i rodzaje kosztu tej estymacji; wartości nieujemne) i wymaganym komentarzem (min. CamEstimates.JustificationLength znaków) –
    /// zapis do „Harmonogram i budżet” jak przy zatwierdzeniu, status Zatwierdzona, w historii „poprawiona przez Finanse: było → jest”
    /// z komentarzem. Kolejny cykl tygodniowy startuje od poprawionej estymacji (ostatnio zatwierdzona). Zmieniona od wczytania – odmowa.
    /// </summary>
    public CamOutcome Correct(CamEstimate estimate, IReadOnlyList<CamEstimateLine> lines, string comment)
    {
        if (estimate.Status is not (CamStatuses.Sent or CamStatuses.Approved))
            return new CamOutcome(false, "Poprawić można tylko estymację wysłaną albo zatwierdzoną.");
        if (comment.Trim().Length < CamEstimates.JustificationLength)
            return new CamOutcome(false, $"Podaj komentarz – co i dlaczego poprawiasz (min. {CamEstimates.JustificationLength} znaków).");
        var values = new Dictionary<(char, int), decimal>();
        foreach (var line in lines)
        {
            if (!estimate.Lines.Any(l => l.Kind == line.Kind && l.Year == line.Year))
                return new CamOutcome(false, $"Estymacja WP {estimate.Wp} nie ma wiersza {CamParts.Text([line.Kind])} {line.Year} – odśwież.");
            if (line.Value < 0)
                return new CamOutcome(false, $"Wartość {CamParts.Text([line.Kind])} {line.Year} nie może być ujemna.");
            values[(line.Kind, line.Year)] = line.Value;
        }
        var corrected = estimate with
        {
            Lines = [.. estimate.Lines.Select(l => values.TryGetValue((l.Kind, l.Year), out var v) ? l with { Value = v } : l)],
        };
        var changes = YearChanges(estimate, corrected);
        if (changes.Count == 0)
            return new CamOutcome(false, "Wartości bez zmian – użyj „Zatwierdź”.");
        if (Changed(estimate, estimate.Status))
            return new CamOutcome(false, $"Estymację WP {estimate.Wp} zmieniono w międzyczasie – odśwież listę i sprawdź ją ponownie.");
        if (packages() is null)
            return new CamOutcome(false, "Moduł Projekty niedostępny – nie można zapisać estymacji w „Harmonogram i budżet”.");
        var (error, applied) = Apply(corrected);
        return error is not null ? new CamOutcome(false, $"Nie zatwierdzono – {error}")
            : Review(corrected, CamStatuses.Approved, comment.Trim(),
                $"poprawiona przez Finanse ({string.Join("; ", changes)}) i zatwierdzona – „Harmonogram i budżet”: {applied}");
    }

    /// <summary>
    /// Nowa runda estymacji programu w cyklu (panel etapu „Zatwierdzenie ETC”): estymacje wysłane i zatwierdzone wracają do CAM-ów jako
    /// zwrócone z komentarzem Finansów jako uwagą (min. CamEstimates.JustificationLength znaków); „Harmonogram i budżet” bez zmian –
    /// zostają wartości ostatniego zatwierdzenia do ponownego zatwierdzenia. Szkice, zwrócone i brakujące – bez zmian. Jeden wpis w dzienniku.
    /// </summary>
    public CamOutcome NewRound(string project, CamCycle cycle, string comment)
    {
        if (comment.Trim().Length < CamEstimates.JustificationLength)
            return new CamOutcome(false, $"Podaj komentarz dla CAM-ów – po co nowa runda (min. {CamEstimates.JustificationLength} znaków).");
        var returned = new List<string>();
        var failed = new List<string>();
        foreach (var estimate in store.Estimates(cycle.Period, project: project).Where(e => e.Status is CamStatuses.Sent or CamStatuses.Approved))
        {
            var outcome = Review(estimate, CamStatuses.Returned, comment.Trim(), estimate.Status == CamStatuses.Approved
                ? "nowa runda estymacji – zatwierdzona wraca do CAM-a, „Harmonogram i budżet” bez zmian do ponownego zatwierdzenia"
                : "nowa runda estymacji – zwrócona do CAM-a", journal: false);
            (outcome.Ok ? returned : failed).Add($"{estimate.Wp} ({estimate.Cam})");
        }
        if (returned.Count > 0)
            services.Journal.Add(Area, $"Nowa runda estymacji {project} (cykl {cycle.Period}): do CAM-ów wróciło {returned.Count} – {comment.Trim()}", project);
        var message = returned.Count == 0 && failed.Count == 0 ? "Brak wysłanych ani zatwierdzonych estymacji – nic nie wróciło do CAM-ów."
            : $"Nowa runda: do CAM-ów wróciło {returned.Count} estymacji." + (failed.Count > 0 ? $" Nie udało się (zmienione w międzyczasie): {string.Join(", ", failed)}." : "");
        return new CamOutcome(failed.Count == 0, message);
    }

    /// <summary>Estymacja w bazie ma inny status albo wersję niż wczytana (zmieniona w międzyczasie).</summary>
    private bool Changed(CamEstimate estimate, string status) =>
        store.Estimate(estimate.Project, estimate.Wp, estimate.Cycle, estimate.Cam) is not { } current || current.Status != status || current.UpdatedAt != estimate.UpdatedAt;

    /// <summary>
    /// Zapis estymacji do „Harmonogram i budżet” programu (rodzaje kosztu części – sumy lat; daty – część CAM-a głównego): błąd zapisu
    /// słownika (null – zapisano) i opis zapisanych kolumn.
    /// </summary>
    private (string? Error, string Applied) Apply(CamEstimate estimate)
    {
        decimal? Total(char kind) => estimate.Has(kind) ? estimate.Total(kind) : null;
        var (hours, material, other) = (Total(CamLineKinds.Hours), Total(CamLineKinds.Material), Total(CamLineKinds.Other));
        var overhead = Total(CamLineKinds.MaterialOverhead);
        var applied = new[]
        {
            hours is { } h ? $"ETC HOURS {h:0.##}" : null,
            material is { } m ? $"ETC MATERIAL {m:0.##} {estimate.Currency}" : null,
            overhead is { } v ? $"ETC MATERIAL OVERHEAD {v:0.##} {estimate.Currency}" : null,
            other is { } o ? $"ETC OTHER {o:0.##} {estimate.Currency}" : null,
        }.OfType<string>().ToList();
        var text = applied.Count == 0 ? "daty" : string.Join(", ", applied);
        if (packages() is not { } source)
            return ("moduł Projekty niedostępny – nie można zapisać estymacji w „Harmonogram i budżet”.", text);
        return (source.ApplyEstimate(estimate.Project, estimate.Wp, hours, material, estimate.Currency, estimate.ForecastStart, estimate.ForecastFinish,
            estimate.ActualStart, estimate.ActualFinish, other, overhead), text);
    }

    /// <summary>Zmienione wartości lat: „godziny 2027: 100 → 120”.</summary>
    private static List<string> YearChanges(CamEstimate before, CamEstimate after)
    {
        static string N(decimal v) => v.ToString("#,0.##", System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));
        return [.. after.Lines.Join(before.Lines, l => (l.Kind, l.Year), l => (l.Kind, l.Year), (a, b) => (a, b))
            .Where(x => x.a.Value != x.b.Value).OrderBy(x => x.a.Kind).ThenBy(x => x.a.Year)
            .Select(x => $"{CamParts.Text([x.a.Kind])} {x.a.Year}: {N(x.b.Value)} → {N(x.a.Value)}")];
    }

    /// <summary>Szczegóły estymacji dla Finansów: estymacja z bazy (wiersze lat) i historia zdarzeń; null – nie zapisana.</summary>
    public (CamEstimate Estimate, IReadOnlyList<CamEstimateEvent> History)? Detail(string project, string wp, string cycle, string cam) =>
        store.Estimate(project, wp, cycle, cam) is { } estimate ? (estimate, History(estimate)) : null;

    /// <summary>Zwrot do CAM-a z wymaganą uwagą analityka (min. CamEstimates.JustificationLength znaków).</summary>
    public CamOutcome Return(CamEstimate estimate, string note)
    {
        if (estimate.Status != CamStatuses.Sent)
            return new CamOutcome(false, "Zwrócić można tylko estymację wysłaną przez CAM-a.");
        if (note.Trim().Length < CamEstimates.JustificationLength)
            return new CamOutcome(false, $"Podaj uwagę dla CAM-a (min. {CamEstimates.JustificationLength} znaków).");
        return Review(estimate, CamStatuses.Returned, note.Trim(), "zwrócona do CAM-a");
    }

    /// <summary>
    /// Estymacje programu w cyklu (etap przebiegu „Estymacje CAM”): wymagane części WP (część na każdego CAM-a – CamParts) – z CAM-em, niezakończone (bez zapisanej estymacji –
    /// Do uzupełnienia, bez wartości) i zapisane estymacje pozostałych WP (Required false).
    /// </summary>
    public CamReview Program(string project, CamCycle cycle) => Review(packages()?.ProjectWorkPackages(project) ?? [], cycle, project);

    /// <summary>
    /// Postęp estymacji programów z otwartym cyklem (monitoring finansisty w module CAM; cycles – OpenCycles): wymagane WP wobec
    /// zatwierdzonych, każdy program w cyklu swojego przebiegu.
    /// </summary>
    public CamReview Progress(IReadOnlyDictionary<string, CamCycle> cycles)
    {
        var wps = (packages()?.ProjectWorkPackages(null) ?? []).Where(w => cycles.ContainsKey(w.Project)).ToList();
        var periods = cycles.Values.Select(c => c.Period).Distinct().Order().ToList();
        var cycle = periods.Count == 1 ? cycles.Values.First() : new CamCycle(string.Join(", ", periods), null);
        return new CamReview(cycle, [.. wps.GroupBy(w => w.Project, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => Review([.. g], cycles[g.Key], g.Key).Items)]);
    }

    /// <summary>Postęp estymacji cyklu z kalendarza we wszystkich programach (bez modułu Przebiegi).</summary>
    public CamReview Progress(CamCycle monthly, CamCycle? weekly = null)
    {
        var wps = packages()?.ProjectWorkPackages(null) ?? [];
        var byCycle = wps.GroupBy(w => w.WeeklyCycle).ToList();
        weekly ??= byCycle.Any(g => g.Key) ? Cycle(true) : null;
        return new CamReview(monthly, [.. byCycle.SelectMany(g => Review([.. g], g.Key ? weekly! : monthly, null).Items)]);
    }

    /// <summary>
    /// Powiadomienia CAM (etap przebiegu „Powiadomienie CAM”): CAM-owie z zaległymi wymaganymi estymacjami programu w cyklu (brak, szkic,
    /// zwrócona) – jedna wiadomość na CAM-a z listą WP, terminem i uwagami do zwróconych; CAM powiadomiony w cyklu – pominięty (resend –
    /// ponownie); adres ze słownika Osoby; każde powiadomienie zapisane (także brak adresu i błąd wysyłki), dziennik.
    /// </summary>
    public CamNotifyResult Notify(string project, CamCycle cycle, long? pinId, bool resend)
    {
        var review = Program(project, cycle);
        var pending = review.Items.Where(i => i.Required && i.Status is CamStatuses.ToDo or CamStatuses.Draft or CamStatuses.Returned)
            .GroupBy(i => i.Cam, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var notified = resend ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : store.Notifications(project, cycle.Period).Where(n => n.Result == CamNotificationResults.Sent).Select(n => n.Cam).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var people = Cams().ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
        var sent = new List<CamNotification>();
        foreach (var group in pending.Where(g => !notified.Contains(g.Key)))
        {
            var person = people.GetValueOrDefault(group.Key) ?? new CamPerson(group.Key, group.Key);
            var (subject, body) = CamEstimates.Notification(project, review.Cycle, person, [.. group]);
            var (result, message) = (CamNotificationResults.Sent, (string?)null);
            if (person.Email is null)
                (result, message) = (CamNotificationResults.NoEmail, "brak adresu e-mail w słowniku Osoby");
            else
            {
                try
                {
                    (mail ?? throw new InvalidOperationException("wysyłka e-mail niedostępna w tej aplikacji")).Send(person.Email, subject, body);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    (result, message) = (CamNotificationResults.Failed, ex.Message);
                }
            }
            var notification = new CamNotification(person.Code, person.Name, person.Email, services.Clock.Now, services.User.Account,
                string.Join(", ", group.Select(i => i.Wp)), result, message);
            store.AddNotification(project, cycle.Period, notification, pinId);
            sent.Add(notification);
        }
        if (sent.Count > 0)
            services.Journal.Add(Area, $"Powiadomienia CAM {project} (cykl {cycle.Period}): " +
                string.Join("; ", sent.Select(n => $"{n.Name} – {n.Result}{(n.Message is null ? "" : $" ({n.Message})")}")), project);
        return new CamNotifyResult(sent, [.. pending.Select(g => g.Key).Where(notified.Contains)]);
    }

    /// <summary>Powiadomienia programu w cyklu z nazwiskami CAM-ów, od najnowszego.</summary>
    public IReadOnlyList<CamNotification> Notifications(string project, string cycle)
    {
        var people = Cams().ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
        return [.. store.Notifications(project, cycle).Select(n => n with { Name = people.GetValueOrDefault(n.Cam)?.Name ?? n.Cam })];
    }

    /// <summary>Zapisane estymacje programu w cyklu (kolory struktury programu) – bez listy wymaganych WP.</summary>
    public IReadOnlyList<CamReviewItem> Saved(string project, string period) =>
        store.Estimates(period, project: project).Select(e => Item(e, e.Wp, false)).ToList();

    /// <summary>Decyzja o estymacji z listy przebiegu: estymacja z bazy, a zmieniona od wczytania listy (Version) – odmowa.</summary>
    public CamOutcome Decide(CamReviewItem item, Func<CamEstimate, CamOutcome> decision) =>
        store.Estimate(item.Project, item.Wp, item.Period, item.Cam) is { } current && item.Version is not null && current.UpdatedAt == item.Version
            ? decision(current)
            : new CamOutcome(false, $"Estymację WP {item.Wp} zmieniono w międzyczasie albo jej nie zapisano – odśwież listę i sprawdź ją ponownie.");

    private CamReview Review(IReadOnlyList<CamWorkPackage> wps, CamCycle cycle, string? project)
    {
        var saved = store.Estimates(cycle.Period, project: project)
            .ToDictionary(e => (e.Project.ToUpperInvariant(), e.Wp.ToUpperInvariant(), e.Cam.ToUpperInvariant()));
        var items = new List<CamReviewItem>();
        foreach (var wp in wps)
        {
            var key = (wp.Project.ToUpperInvariant(), wp.Wp.ToUpperInvariant(), wp.Cam.ToUpperInvariant());
            items.Add(saved.Remove(key, out var stored) ? Item(stored, wp.Name, !wp.Finished) with { Part = CamParts.Text(wp.Kinds) }
                : new CamReviewItem(wp.Project, wp.Wp, cycle.Period, wp.Name, wp.Cam, !wp.Finished, CamStatuses.ToDo, 0, 0, wp.Currency, null, null, null,
                    null, null, null, null, null, CamParts.Text(wp.Kinds)));
        }
        items.AddRange(saved.Values.Select(e => Item(e, e.Wp, false)));
        return new CamReview(cycle, items.OrderBy(i => i.Project, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Wp, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Cam, StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>Pozycja przeglądu z zapisanej estymacji (po decyzji – z wymagalnością i nazwą pozycji z listy).</summary>
    public static CamReviewItem Item(CamEstimate e, string name, bool required) =>
        new(e.Project, e.Wp, e.Cycle, name, e.Cam, required, e.Status, e.Total(CamLineKinds.Hours), e.Total(CamLineKinds.Material), e.Currency,
            e.ForecastFinish, e.Justification, e.ReviewNote, e.SubmittedAt, e.SubmittedBy, e.ReviewedAt, e.ReviewedBy, e.EstimateId is null ? null : e.UpdatedAt,
            CamParts.Text(e.Kinds), e.Has(CamLineKinds.Other) ? e.Total(CamLineKinds.Other) : null,
            e.Has(CamLineKinds.MaterialOverhead) ? e.Total(CamLineKinds.MaterialOverhead) : null);

    /// <summary>Zatwierdzone estymacje cyklu (wszyscy CAM-owie) – do ponownego otwarcia.</summary>
    public IReadOnlyList<CamEstimate> Approved(CamCycle cycle) =>
        store.Estimates(cycle.Period).Where(e => e.Status == CamStatuses.Approved).OrderByDescending(e => e.ReviewedAt).ToList();

    /// <summary>
    /// Ponowne otwarcie zatwierdzonej estymacji z wymaganym komentarzem (min. CamEstimates.JustificationLength znaków): wraca do CAM-a
    /// jako zwrócona z komentarzem jako uwagą analityka; „Harmonogram i budżet” bez zmian – zostają wartości ostatniego zatwierdzenia
    /// do ponownego zatwierdzenia poprawionej estymacji.
    /// </summary>
    public CamOutcome Reopen(CamEstimate estimate, string comment)
    {
        if (estimate.Status != CamStatuses.Approved)
            return new CamOutcome(false, "Otworzyć ponownie można tylko zatwierdzoną estymację.");
        if (comment.Trim().Length < CamEstimates.JustificationLength)
            return new CamOutcome(false, $"Podaj powód ponownego otwarcia (min. {CamEstimates.JustificationLength} znaków).");
        return Review(estimate, CamStatuses.Returned, comment.Trim(),
            "otwarta ponownie po zatwierdzeniu – „Harmonogram i budżet” bez zmian do ponownego zatwierdzenia");
    }

    public IReadOnlyList<CamEstimateEvent> History(CamEstimate estimate) => estimate.EstimateId is { } id ? store.Events(id) : [];

    /// <summary>Ostatnia zatwierdzona estymacja WP z wcześniejszego cyklu (punkt odniesienia w formularzu).</summary>
    public CamEstimate? LastApproved(CamEstimate estimate) => store.LastApproved(estimate.Project, estimate.Wp, estimate.Cycle, estimate.Cam);

    private CamOutcome Review(CamEstimate estimate, string status, string? note, string summary, bool journal = true)
    {
        var now = services.Clock.Now;
        var user = services.User.Account;
        try
        {
            var saved = store.Save(estimate with { Status = status, ReviewNote = note ?? estimate.ReviewNote, ReviewedAt = now, ReviewedBy = user },
                new CamEstimateEvent(now, user, status, summary, note));
            if (journal)
                services.Journal.Add(Area, $"Estymacja WP {estimate.Wp} ({estimate.Project}, CAM {estimate.Cam}): {summary}", estimate.Project);
            return new CamOutcome(true, $"Estymacja WP {estimate.Wp}: {summary}.", saved);
        }
        catch (CamConflictException ex)
        {
            return new CamOutcome(false, ex.Message);
        }
    }
}
