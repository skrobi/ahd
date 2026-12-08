using PzlEv.Modules.Cam.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Cam.Services;

/// <summary>
/// Metody mostka ekranu webowego CAM (dawniej ekran WPF): Cam.Get (CAM-owie, cykl), Cam.Load (WP CAM-a ze struktur programów
/// i lista zadań cyklu), Cam.Worklist (lista zadań od nowa – tylko estymacje), Cam.Results (wyniki EV w zakresie i walucie), Cam.Open
/// (formularz WP), Cam.Calculate (wyliczenia formularza), Cam.Save (szkic albo wysyłka do Finansów), Cam.Progress (postęp estymacji
/// wszystkich programów – raz na cykl, dalej „Odśwież”). WP wczytane dla CAM-a i otwarte estymacje trzyma ekran.
/// Test – bez uprawnień (wybór CAM-a z listy).
/// </summary>
public sealed class CamApi(CamService service)
{
    private readonly Lock _gate = new();
    // WP wczytane dla każdego CAM-a – odpowiedź wcześniej wybranego CAM-a, która przyjdzie później, nie zastępuje bieżącego.
    private readonly Dictionary<string, Loaded> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string, string), (CamWorkPackage Wp, CamEstimate Estimate)> _opened = [];
    private (string Cycle, CamProgress Progress)? _progress;

    /// <summary>WP CAM-a (wszystkie – wyniki EV), cykle programów otwarte dla CAM-ów (lista zadań – tylko ich WP) i lista zadań.</summary>
    private sealed record Loaded(CamPerson Cam, IReadOnlyList<CamWorkPackage> Wps, IReadOnlyDictionary<string, CamCycle> Cycles, IReadOnlyList<CamWorkItem> Items);

    public void Register(BridgeRouter router)
    {
        router.Register("Cam.Get", ct => Task.Run(() => Get(), ct));
        router.Register<CamLoadRequest, CamWorklist>("Cam.Load", (r, ct) => Task.Run(() => Load(r.Cam, r.Refresh), ct));
        router.Register<CamRequest, CamWorklist>("Cam.Worklist", (r, ct) => Task.Run(() => Worklist(r.Cam), ct));
        router.Register<CamResultsRequest, CamResultsView>("Cam.Results", (r, ct) => Task.Run(() => Results(r), ct));
        router.Register<CamWpRequest, CamEditor>("Cam.Open", (r, ct) => Task.Run(() => Open(r), ct));
        router.Register<CamDraftRequest, CamEditorCalc>("Cam.Calculate", (r, ct) => Task.Run(() => Calculate(r), ct));
        router.Register<CamSaveRequest, CamSaveResult>("Cam.Save", (r, ct) => Task.Run(() => Save(r), ct));
        router.Register<CamProgressRequest, CamProgress>("Cam.Progress", (r, ct) => Task.Run(() => Progress(r.Refresh), ct));
    }

    public CamStart Get()
    {
        if (!service.Available)
            return new CamStart(false, "Moduł Projekty niedostępny – brak danych WP.", [], "");
        var cams = service.Cams();
        return new CamStart(true, cams.Count == 0 ? "Brak CAM-ów – przypisz CAM do WP w strukturze programu („WP i CAM”)." : "",
            [.. cams.Select(c => new CamPersonView(c.Code, c.Label))], CamScreen.CycleText(service.Cycle(), null));
    }

    /// <summary>
    /// WP CAM-a ze struktur programów, cykle programów, w których przebieg doszedł do etapu ETC (CamService.OpenCycles),
    /// lista zadań – tylko WP tych programów, w cyklu ich przebiegu. Koszty i produkcja programu – z sesji struktury programu
    /// (pierwszy odczyt programu – wolny, kolejne CAM-y i powrót na ekran – z pamięci); refresh – od nowa.
    /// </summary>
    public CamWorklist Load(string cam, bool refresh = false)
    {
        var person = service.Cams().FirstOrDefault(c => Same(c.Code, cam)) ?? throw new BridgeException("NotFound", $"CAM {cam} nie ma WP w programach – odśwież listę.");
        var wps = service.WorkPackages(person.Code, refresh);
        var cycles = service.OpenCycles(wps);
        var loaded = new Loaded(person, wps, cycles, service.Worklist(wps, cycles));
        lock (_gate)
        {
            _loaded[person.Code.Trim()] = loaded;
            _opened.Clear();
        }
        return View(loaded);
    }

    /// <summary>Lista zadań od nowa (po zamknięciu formularza): tylko estymacje cyklu z bazy, WP bez zmian (pełny odczyt – Cam.Load).</summary>
    public CamWorklist Worklist(string cam)
    {
        var loaded = Current(cam);
        loaded = loaded with { Items = service.Worklist(loaded.Wps, loaded.Cycles) };
        lock (_gate)
            _loaded[loaded.Cam.Code.Trim()] = loaded;
        return View(loaded);
    }

    public CamResultsView Results(CamResultsRequest request)
    {
        var wps = Current(request.Cam).Wps;
        var currency = CamScreen.Currency(wps, request.Currency);
        return new CamResultsView(request.Scope, currency, CamResults.SingleCurrency(wps), CamScreen.Results(wps, request.Scope, currency));
    }

    public CamEditor Open(CamWpRequest request)
    {
        var item = Current(request.Cam).Items.FirstOrDefault(i => Same(i.Wp.Project, request.Project) && Same(i.Wp.Wp, request.Wp))
            ?? throw new BridgeException("NotFound", $"WP {request.Wp} ({request.Project}) nie ma na liście zadań – odśwież.");
        lock (_gate)
            _opened[Key(request.Project, request.Wp)] = (item.Wp, item.Estimate);
        return Editor(item.Wp, item.Estimate);
    }

    public CamEditorCalc Calculate(CamDraftRequest request)
    {
        var (wp, estimate) = Opened(request.Project, request.Wp);
        var current = Apply(estimate, request.Draft);
        return CamScreen.Calculate(wp, current with { Lines = [.. current.Lines.Where(l => wp.Has(l.Kind))] }, request.Draft.InvalidValues);
    }

    /// <summary>Szkic (Submit false) albo wysyłka do zatwierdzenia – CamService.Save (walidacja, blokada po wysłaniu, konflikt wersji, dziennik).</summary>
    public CamSaveResult Save(CamSaveRequest request)
    {
        var (wp, estimate) = Opened(request.Project, request.Wp);
        // Wartość, której nie da się odczytać, zostawiłaby inną liczbę niż widoczna – zapis odmówiony.
        if (request.Draft.InvalidValues)
            return new CamSaveResult(false, "Nie zapisano – popraw wartości oznaczone w tabeli.", null);
        var outcome = service.Save(wp, Apply(estimate, request.Draft), request.Submit);
        if (!outcome.Ok || outcome.Estimate is not { } saved)
            return new CamSaveResult(false, outcome.Message, null);
        lock (_gate)
            _opened[Key(request.Project, request.Wp)] = (wp, saved);
        return new CamSaveResult(true, outcome.Message, Editor(wp, saved));
    }

    /// <summary>
    /// Postęp estymacji programów, w których przebieg doszedł do etapu ETC (struktura każdego programu z CAM-ami) – raz na zestaw cykli,
    /// Refresh – od nowa.
    /// </summary>
    public CamProgress Progress(bool refresh)
    {
        // Bez modułu Przebiegi – cykl z kalendarza we wszystkich programach (jak dotąd).
        var cycles = service.RunCycles();
        var key = cycles is null ? service.Cycle().Period
            : string.Join(";", cycles.OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c => $"{c.Key}={c.Value.Period}"));
        lock (_gate)
            if (!refresh && _progress is { } cached && cached.Cycle == key)
                return cached.Progress;
        var review = cycles is null ? service.Progress(service.Cycle()) : service.Progress(cycles);
        var progress = CamScreen.Progress(review, review.Cycle, service.Cams(), DateOnly.FromDateTime(DateTime.Today));
        lock (_gate)
            _progress = (key, progress);
        return progress;
    }

    private CamEditor Editor(CamWorkPackage wp, CamEstimate estimate)
    {
        static IReadOnlyList<CamLineView> Lines(CamEstimate e, char kind) => [.. e.Of(kind).Select(l => new CamLineView(l.Year, l.Proposal, l.Value))];
        return new CamEditor(wp.Project, wp.Wp, wp.Name, CamScreen.Subtitle(wp), estimate.Status, CamStatuses.Editable(estimate.Status),
            estimate.Status == CamStatuses.Returned ? estimate.ReviewNote : null, CamScreen.Context(wp, service.LastApproved(estimate)),
            estimate.ForecastStart, estimate.ForecastFinish, estimate.ActualStart, estimate.ActualFinish, estimate.Justification ?? "",
            Lines(estimate, CamLineKinds.Hours), Lines(estimate, CamLineKinds.Material), CamScreen.HoursSource(wp), CamScreen.MaterialSource(wp),
            CamScreen.ActualNote(wp), CamScreen.History(service.History(estimate)), CamScreen.Calculate(wp, estimate, false),
            Lines(estimate, CamLineKinds.Other), CamScreen.OtherSource(wp), CamParts.Text(wp.Kinds),
            [.. wp.Parts.Select(k => k switch
            {
                CamLineKinds.Hours => "hours", CamLineKinds.Material => "materials", CamLineKinds.MaterialOverhead => "overheads", _ => "others",
            })], wp.Main, Lines(estimate, CamLineKinds.MaterialOverhead), CamScreen.OverheadSource(wp));
    }

    /// <summary>Estymacja z wartości formularza .</summary>
    public static CamEstimate Apply(CamEstimate estimate, CamDraft draft) => estimate with
    {
        ForecastStart = draft.ForecastStart,
        ForecastFinish = draft.ForecastFinish,
        ActualStart = draft.ActualStart,
        ActualFinish = draft.ActualFinish,
        Justification = string.IsNullOrWhiteSpace(draft.Justification) ? null : draft.Justification.Trim(),
        Lines = [.. (draft.Hours ?? []).Select(l => new CamEstimateLine(CamLineKinds.Hours, l.Year, l.Proposal, l.Value)),
                 .. (draft.Materials ?? []).Select(l => new CamEstimateLine(CamLineKinds.Material, l.Year, l.Proposal, l.Value)),
                 .. (draft.Overheads ?? []).Select(l => new CamEstimateLine(CamLineKinds.MaterialOverhead, l.Year, l.Proposal, l.Value)),
                 .. (draft.Others ?? []).Select(l => new CamEstimateLine(CamLineKinds.Other, l.Year, l.Proposal, l.Value))],
    };

    private static CamWorklist View(Loaded loaded) =>
        new(loaded.Cam.Code, CamScreen.CyclesText(loaded.Cycles, loaded.Wps), CamScreen.ProgressText(loaded.Items), CamScreen.LoadStatus(loaded.Cam, loaded.Wps),
            [.. loaded.Items.Select(CamScreen.Row)], CamResults.SingleCurrency(loaded.Wps));

    private Loaded Current(string cam)
    {
        lock (_gate)
            if (_loaded.TryGetValue(cam.Trim(), out var loaded))
                return loaded;
        throw new BridgeException("Stale", $"WP CAM-a {cam} nie są wczytane – odśwież.");
    }

    private (CamWorkPackage Wp, CamEstimate Estimate) Opened(string project, string wp)
    {
        lock (_gate)
            if (_opened.TryGetValue(Key(project, wp), out var opened))
                return opened;
        throw new BridgeException("Stale", $"Formularz WP {wp} ({project}) nie jest otwarty – otwórz go z listy ponownie.");
    }

    private static (string, string) Key(string project, string wp) => (project.Trim().ToUpperInvariant(), wp.Trim().ToUpperInvariant());

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
