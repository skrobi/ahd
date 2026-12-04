using System.Collections.Concurrent;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka zakładki Przebieg ekranu webowego programu (docs/pipeline-fazy.md, rozdz. 4.2): Projects.GetRun (uruchomienia, etapy,
/// problemy), Projects.StartRun, ContinueRun, ConfirmStep (z komentarzem – także akceptacja błędów), RerunStep – przebieg w tle przez
/// kontrakt IRunLauncher (modułu Przebiegi); zdarzenie Projects.RunProgress. Akcje – tylko na najnowszym, niezamrożonym uruchomieniu
/// programu, gdy przebieg nie trwa; bramki etapów sprawdza RunService.
/// </summary>
public sealed class RunApi(Func<IRunLauncher?> runs, Func<Func<Task<string?>>, Task<string?>> onUi)
{
    public const int Pins = 10;
    /// <summary>Uruchomienia przeglądane w poszukiwaniu zamknięć wcześniejszych okresów (porównanie).</summary>
    public const int ComparePins = 60;
    public const int MaxPerCheck = 100;
    public const int MaxResolved = 200;

    private readonly ConcurrentDictionary<string, string> _progress = new(StringComparer.OrdinalIgnoreCase);
    private IRunLauncher? _subscribed;

    public void Register(BridgeRouter router)
    {
        router.Register<RunScreenRequest, RunScreenView>("Projects.GetRun", (request, _) =>
        {
            Subscribe(router);
            return Task.FromResult(View(Code(request.Code), request.PinId, request.ComparePinId));
        });
        router.Register<ProjectCodeRequest, RunActionResult>("Projects.StartRun", async (request, _) =>
        {
            var launcher = Launcher(router);
            var code = Code(request.Code);
            if (Busy(launcher, code))
                throw new BridgeException("Refused", "Przebieg programu już trwa.");
            return Result(await onUi(() => launcher.Start(code)), "Przebieg uruchomiony.");
        });
        router.Register<RunStepRequest, RunActionResult>("Projects.ContinueRun", async (request, _) =>
        {
            var (launcher, code, pin) = Actionable(router, request);
            if (!launcher.CanContinue(pin.PinId))
                throw new BridgeException("Refused", "Przebieg nie ma etapu do wykonania – potwierdź albo wykonaj ponownie etap, na którym stoi.");
            return Result(await onUi(() => launcher.Continue(code, pin.PinId)), "Przebieg – dalsze etapy.");
        });
        router.Register<RunStepRequest, RunActionResult>("Projects.ConfirmStep", async (request, _) =>
        {
            var (launcher, code, pin) = Actionable(router, request);
            if (string.IsNullOrWhiteSpace(request.Comment))
                throw new BridgeException("Refused", "Potwierdzenie wymaga komentarza – napisz, dlaczego akceptujesz.");
            if (!launcher.CanConfirm(pin.PinId, request.StepNo))
                throw new BridgeException("Refused", $"Etap {request.StepNo} nie wymaga potwierdzenia.");
            return Result(await onUi(() => launcher.Confirm(code, pin.PinId, request.StepNo, request.Comment.Trim())), $"Etap {request.StepNo} potwierdzony – przebieg idzie dalej.");
        });
        router.Register<RunStepRequest, RunActionResult>("Projects.RerunStep", async (request, _) =>
        {
            var (launcher, code, pin) = Actionable(router, request);
            if (!launcher.CanRerun(pin.PinId, request.StepNo))
                throw new BridgeException("Refused", $"Etapu {request.StepNo} nie można teraz wykonać ponownie.");
            return Result(await onUi(() => launcher.Rerun(code, pin.PinId, request.StepNo)), $"Etap {request.StepNo} – ponowne wykonanie.");
        });
    }

    /// <summary>
    /// Widok zakładki: wybrane uruchomienie (pinId spoza programu – NotFound) albo najnowsze; porównanie z compareTo (spoza programu – NotFound;
    /// 0 – bez porównania) albo z poprzednim zakończonym uruchomieniem.
    /// </summary>
    public RunScreenView View(string code, long? pinId, long? compareTo = null)
    {
        if (runs() is not { } launcher)
            return new RunScreenView(code, false, false, null, [], null, [], [], false, false);
        var history = launcher.Pins(code, ComparePins);
        var pins = history.Take(Pins).ToList();
        var latest = pins.Count > 0 ? pins[0] : null;
        var pin = pinId is { } id ? history.FirstOrDefault(p => p.PinId == id) ?? throw new BridgeException("NotFound", "Nie ma takiego uruchomienia przebiegu programu.") : latest;
        var running = Busy(launcher, code);
        var views = pins.Select(p => Pin(p, p.PinId == latest?.PinId)).ToList();
        if (pin is null)
            return new RunScreenView(code, true, running, Progress(code, running), views, null, [], [], !running, false);
        var act = pin.PinId == latest!.PinId && !pin.IsFrozen && !running;
        var steps = launcher.Steps(pin.PinId).OrderBy(s => s.StepNo)
            .Select(s => new RunStepWebView(s.StepNo, s.Name, s.Action, s.Status, s.StartedAt, s.FinishedAt, s.ActedBy, s.Errors, s.Warnings, s.Comment,
                act && launcher.CanConfirm(pin.PinId, s.StepNo), act && launcher.CanRerun(pin.PinId, s.StepNo)))
            .ToList();
        var options = CompareOptions(history, pin);
        var basePin = compareTo switch
        {
            0 => null,
            { } other => history.FirstOrDefault(p => p.PinId == other && p.PinId != pin.PinId) ?? throw new BridgeException("NotFound", "Nie ma takiego uruchomienia do porównania."),
            null => history.SkipWhile(p => p.PinId != pin.PinId).Skip(1).FirstOrDefault(p => p.Status != RunStatuses.Running),
        };
        var issues = Real(launcher.Issues(pin.PinId));
        var before = basePin is null ? null : Real(launcher.Issues(basePin.PinId));
        var (problems, comparison) = Compare(issues, before, basePin is null ? null : Pin(basePin, basePin.PinId == latest.PinId));
        return new RunScreenView(code, true, running, Progress(code, running), views, Pin(pin, pin.PinId == latest.PinId), steps,
            problems, !running, act && launcher.CanContinue(pin.PinId), issues.Count,
            options.Select(p => Pin(p, p.PinId == latest.PinId)).ToList(),
            comparison,
            // Okno „Uzupełnij parametry” etapu Weryfikacja programu: zestawy walutowe ACTUALS (bez szablonów przebiegu z listy słownika).
            ProjectService.CurrencySetOptions);
    }

    /// <summary>Uruchomienia do porównania: wcześniejsze z ostatnich Pins oraz zamknięcia wcześniejszych okresów (IsPeriodClose; od najnowszego).</summary>
    public static IReadOnlyList<RunPinRow> CompareOptions(IReadOnlyList<RunPinRow> history, RunPinRow pin)
    {
        var earlier = history.SkipWhile(p => p.PinId != pin.PinId).Skip(1).Where(p => p.Status != RunStatuses.Running).ToList();
        return earlier.Take(Pins).Concat(earlier.Skip(Pins).Where(p => p.IsPeriodClose)).ToList();
    }

    private static List<RunIssueRow> Real(IReadOnlyList<RunIssueRow> issues) => issues.Where(i => i.Level != CheckLevel.Pass).ToList();

    /// <summary>Klucz problemu w porównaniu: kontrola, poziom, element (bez elementu – opis).</summary>
    private static (string, CheckLevel, string) Key(RunIssueRow i) =>
        (i.CheckName, i.Level, string.IsNullOrWhiteSpace(i.Element) ? i.Message : i.Element.Trim());

    /// <summary>
    /// Problemy uruchomienia (ERROR, potem WARNING, kolejno etapami; na kontrolę najwyżej MaxPerCheck) z oznaczeniem względem uruchomienia
    /// porównywanego (before; null – bez porównania) i porównanie kontroli było → jest.
    /// </summary>
    public static (IReadOnlyList<RunProblemView> Problems, RunComparisonView? Comparison) Compare(IReadOnlyList<RunIssueRow> now, IReadOnlyList<RunIssueRow>? before, RunPinView? basePin = null)
    {
        var old = before?.GroupBy(Key).ToDictionary(g => g.Key, g => g.Sum(i => i.Amount ?? 0m));
        var keys = now.Select(Key).ToHashSet();
        string? Change(RunIssueRow i) => old is null ? null : !old.TryGetValue(Key(i), out var b) ? "new" : b == (i.Amount ?? 0m) ? "same" : "changed";
        var problems = Order(now)
            .GroupBy(i => (i.CheckName, i.Level)).SelectMany(g => g.Take(MaxPerCheck))
            .Select(i => View(i, Change(i), Change(i) == "changed" ? old![Key(i)] : null))
            .ToList();
        if (before is null || basePin is null)
            return (problems, null);
        var resolved = Order(before).Where(i => !keys.Contains(Key(i))).ToList();
        var checks = now.Concat(before).Select(i => (i.CheckName, i.Level)).Distinct()
            .Select(c =>
            {
                var n = now.Where(i => i.CheckName == c.CheckName && i.Level == c.Level).ToList();
                var b = before.Where(i => i.CheckName == c.CheckName && i.Level == c.Level).ToList();
                return new RunCheckDiffView(c.CheckName, c.Level == CheckLevel.Error ? "error" : "warning", n.Concat(b).Select(i => i.StepNo).FirstOrDefault(s => s is not null),
                    n.Count, b.Count, n.Count(i => Change(i) == "new"), resolved.Count(i => i.CheckName == c.CheckName && i.Level == c.Level),
                    Sum(n), Sum(b));
            })
            .OrderBy(c => c.Level == "error" ? 0 : 1).ThenByDescending(c => c.Now).ThenBy(c => c.Check)
            .ToList();
        var changes = now.Select(Change).ToList();
        return (problems, new RunComparisonView(basePin, checks, resolved.Take(MaxResolved).Select(i => View(i, null, null)).ToList(),
            changes.Count(c => c == "new"), changes.Count(c => c == "same"), changes.Count(c => c == "changed"), resolved.Count));
    }

    private static decimal? Sum(List<RunIssueRow> issues) => issues.Any(i => i.Amount is not null) ? issues.Sum(i => i.Amount ?? 0m) : null;

    private static IEnumerable<RunIssueRow> Order(IEnumerable<RunIssueRow> issues) =>
        issues.OrderBy(i => i.Level == CheckLevel.Error ? 0 : 1).ThenBy(i => i.StepNo ?? int.MaxValue).ThenBy(i => i.Id);

    private static RunProblemView View(RunIssueRow i, string? change, decimal? before) =>
        new(i.StepNo, i.CheckName, i.Level == CheckLevel.Error ? "error" : "warning", i.Element, i.Message, i.Amount, change, before);

    /// <summary>Problemy uruchomienia bez porównania.</summary>
    public static IReadOnlyList<RunProblemView> Problems(IReadOnlyList<RunIssueRow> issues) => Compare(Real([.. issues]), null).Problems;

    public static RunPinView Pin(RunPinRow p, bool latest) => new(p.PinId, p.Code, p.PinNo, p.Status, p.StartedAt, p.StartedBy, p.FinishedAt, p.Errors, p.Warnings,
        p.Summary, p.Period, p.IsClosingWeek, p.IsFrozen, p.FrozenText, latest, p.IsPeriodClose);

    private (IRunLauncher Launcher, string Code, RunPinRow Pin) Actionable(BridgeRouter router, RunStepRequest request)
    {
        var launcher = Launcher(router);
        var code = Code(request.Code);
        var pins = launcher.Pins(code, 1);
        if (pins.Count == 0 || pins[0].PinId != request.PinId)
            throw new BridgeException("Refused", "Akcje są dostępne tylko w najnowszym uruchomieniu przebiegu programu – odśwież ekran.");
        if (pins[0].IsFrozen)
            throw new BridgeException("Refused", pins[0].FrozenText);
        if (Busy(launcher, code))
            throw new BridgeException("Refused", "Przebieg programu trwa – poczekaj na zakończenie.");
        return (launcher, code, pins[0]);
    }

    private static bool Busy(IRunLauncher launcher, string code) =>
        launcher.IsRunning(code) || launcher.Pins(code, 1) is [{ Status: RunStatuses.Running }];

    private string? Progress(string code, bool running) => running ? _progress.GetValueOrDefault(code) : null;

    private IRunLauncher Launcher(BridgeRouter router)
    {
        Subscribe(router);
        return runs() ?? throw new BridgeException("Unavailable", "Moduł Przebiegi nie jest uruchomiony.");
    }

    /// <summary>Postęp przebiegu w tle → zdarzenie Projects.RunProgress (raz na kontrakt).</summary>
    private void Subscribe(BridgeRouter router)
    {
        if (runs() is not { } launcher)
            return;
        lock (_progress)
        {
            if (ReferenceEquals(launcher, _subscribed))
                return;
            _subscribed = launcher;
        }
        launcher.Progress += (code, text) =>
        {
            _progress[code] = text;
            router.Publish("Projects.RunProgress", new RunProgressEvent(code, text));
        };
        launcher.Finished += code => _progress.TryRemove(code, out _);
    }

    private static RunActionResult Result(string? refused, string started) => refused is null ? new RunActionResult(true, started) : new RunActionResult(false, refused);

    private static string Code(string? code) =>
        string.IsNullOrWhiteSpace(code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : code.Trim();
}
