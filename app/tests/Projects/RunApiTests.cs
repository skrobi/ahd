using System.Text.Json;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Zakładka Przebieg ekranu webowego: widok uruchomienia, problemy, akcje tylko na najnowszym niezamrożonym uruchomieniu.</summary>
public class RunApiTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1));

    private static RunPinRow Pin(long id, int no, string status, long? frozen = null) =>
        new(id, 5, "2026-T48", "M28", no, At, "u", status == RunStatuses.Running ? null : At.AddMinutes(4), status, null, null, null, null, 1, 1, "s", null,
            FrozenPinId: frozen, FrozenAt: frozen is null ? null : At, FrozenBy: frozen is null ? null : "u");

    private static RunStepRow Step(long pin, int no, string status, int errors = 0) =>
        new(pin, no, $"Etap {no}", RunActions.Checks, status, At, At, "u", errors, 0, null);

    private sealed class FakeRuns : IRunLauncher
    {
        public List<RunPinRow> PinRows { get; } = [];
        public List<RunStepRow> StepRows { get; } = [];
        public List<RunIssueRow> IssueRows { get; } = [];
        public List<string> Calls { get; } = [];
        public bool Running { get; set; }

        public event Action<string>? Finished;
        public event Action<string, string>? Progress;
        public void Report(string code, string text) => Progress?.Invoke(code, text);
        public void Finish(string code) => Finished?.Invoke(code);

        public bool IsRunning(string project) => Running;
        public IReadOnlyDictionary<string, RunPinRow> Latest() => new Dictionary<string, RunPinRow>();
        public IReadOnlyList<RunPinRow> Pins(string project, int count) => PinRows.Take(count).ToList();
        public IReadOnlyList<RunIssueRow> Issues(long pinId) => IssueRows.Where(i => i.PinId == pinId).ToList();
        public IReadOnlyList<RunStepRow> Steps(long pinId) => StepRows.Where(s => s.PinId == pinId).ToList();
        public bool CanContinue(long pinId) => Steps(pinId).Any(s => s.Status == RunStepStatuses.Ready);
        public bool CanConfirm(long pinId, int stepNo) => Steps(pinId).Any(s => s.StepNo == stepNo && s.Status is RunStepStatuses.NeedsAction or RunStepStatuses.Failed);
        public bool CanRerun(long pinId, int stepNo) => Steps(pinId).Any(s => s.StepNo == stepNo && s.Status != RunStepStatuses.Waiting);
        public Task<string?> Start(string project) => Record($"start {project}");
        public Task<string?> Continue(string project, long pinId) => Record($"continue {pinId}");
        public Task<string?> Confirm(string project, long pinId, int stepNo, string comment) => Record($"confirm {pinId} {stepNo} {comment}");
        public Task<string?> Rerun(string project, long pinId, int stepNo) => Record($"rerun {pinId} {stepNo}");

        private Task<string?> Record(string call)
        {
            Calls.Add(call);
            return Task.FromResult<string?>(null);
        }
    }

    private static (BridgeRouter Router, FakeRuns Runs, List<string> Events) Setup()
    {
        var runs = new FakeRuns();
        runs.PinRows.AddRange([Pin(11, 2, RunStatuses.Blocked), Pin(10, 1, RunStatuses.Ok)]);
        runs.StepRows.AddRange([Step(11, 1, RunStepStatuses.Done), Step(11, 2, RunStepStatuses.Failed, 2), Step(11, 3, RunStepStatuses.Waiting), Step(10, 1, RunStepStatuses.Failed)]);
        runs.IssueRows.AddRange([
            new RunIssueRow(1, 11, "Kontrola A", CheckLevel.Warning, "E1", "ostrzeżenie", null, 1),
            new RunIssueRow(2, 11, "Kontrola B", CheckLevel.Error, "E2", "błąd", 120m, 2),
            new RunIssueRow(3, 11, "Kontrola C", CheckLevel.Pass, null, "ok", null, 2),
        ]);
        var events = new List<string>();
        var router = new BridgeRouter(ModuleKeys.Projects) { Send = events.Add };
        new RunApi(() => runs, start => start()).Register(router);
        return (router, runs, events);
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters) =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    [Fact]
    public void View_shows_latest_run_with_steps_actions_and_errors_first()
    {
        var runs = new FakeRuns();
        runs.PinRows.AddRange([Pin(11, 2, RunStatuses.Blocked), Pin(10, 1, RunStatuses.Ok)]);
        runs.StepRows.AddRange([Step(11, 1, RunStepStatuses.Done), Step(11, 2, RunStepStatuses.Failed, 2), Step(10, 1, RunStepStatuses.Failed)]);
        runs.IssueRows.AddRange([
            new RunIssueRow(1, 11, "A", CheckLevel.Warning, null, "w", null, 1),
            new RunIssueRow(2, 11, "B", CheckLevel.Error, null, "e", null, 2),
            new RunIssueRow(3, 11, "C", CheckLevel.Pass, null, "p", null, 2),
        ]);
        var api = new RunApi(() => runs, start => start());

        var view = api.View("M28", null);
        Assert.Equal((11L, true), (view.Pin!.PinId, view.Pin.IsLatest));
        Assert.Equal(["B", "A"], view.Problems.Select(p => p.Check));
        Assert.Equal("error", view.Problems[0].Level);
        Assert.Equal((true, true), (view.Steps[1].CanConfirm, view.Steps[1].CanRerun));
        Assert.True(view.CanStart);
        // Okno „Uzupełnij parametry” (etap Weryfikacja programu): tylko zestawy walutowe ACTUALS, bez szablonów przebiegu.
        Assert.Equal(ProjectSettings.ActualsSets.Select(s => s.Field), view.CurrencySets!.Select(o => o.Value));

        // Starsze uruchomienie – tylko do odczytu.
        var older = api.View("M28", 10);
        Assert.False(older.Pin!.IsLatest);
        Assert.False(older.Steps[0].CanConfirm || older.Steps[0].CanRerun || older.CanContinue);
        Assert.Throws<BridgeException>(() => api.View("M28", 999));

        // Przebieg trwa – bez akcji.
        runs.Running = true;
        var busy = api.View("M28", null);
        Assert.False(busy.CanStart || busy.Steps.Any(s => s.CanConfirm || s.CanRerun));

        Assert.False(new RunApi(() => null, start => start()).View("M28", null).Available);
    }

    [Fact]
    public async Task Confirm_needs_comment_latest_pin_and_confirmable_step()
    {
        var (router, runs, _) = Setup();

        var noComment = await Call(router, "Projects.ConfirmStep", """{"code":"M28","pinId":11,"stepNo":2,"comment":"  "}""");
        Assert.Equal("Refused", noComment.GetProperty("error").GetProperty("code").GetString());
        var older = await Call(router, "Projects.ConfirmStep", """{"code":"M28","pinId":10,"stepNo":1,"comment":"ok"}""");
        Assert.Equal("Refused", older.GetProperty("error").GetProperty("code").GetString());
        var notConfirmable = await Call(router, "Projects.ConfirmStep", """{"code":"M28","pinId":11,"stepNo":1,"comment":"ok"}""");
        Assert.Equal("Refused", notConfirmable.GetProperty("error").GetProperty("code").GetString());

        var ok = await Call(router, "Projects.ConfirmStep", """{"code":"M28","pinId":11,"stepNo":2,"comment":" znany błąd "}""");
        Assert.True(ok.GetProperty("result").GetProperty("started").GetBoolean());
        Assert.Equal(["confirm 11 2 znany błąd"], runs.Calls);
    }

    [Fact]
    public async Task Frozen_or_running_refuses_actions_and_progress_is_published()
    {
        var (router, runs, events) = Setup();
        await Call(router, "Projects.GetRun", """{"code":"M28"}""");
        runs.Report("M28", "Etap 2 – kontrole…");
        Assert.Contains(events, e => e.Contains("Projects.RunProgress") && e.Contains("Etap 2"));
        runs.Running = true;
        Assert.Equal("Etap 2 – kontrole…", (await Call(router, "Projects.GetRun", """{"code":"M28"}""")).GetProperty("result").GetProperty("progress").GetString());
        var start = await Call(router, "Projects.StartRun", """{"code":"M28"}""");
        Assert.Equal("Refused", start.GetProperty("error").GetProperty("code").GetString());

        runs.Running = false;
        runs.PinRows[0] = Pin(11, 2, RunStatuses.Ok, frozen: 11);
        var rerun = await Call(router, "Projects.RerunStep", """{"code":"M28","pinId":11,"stepNo":2}""");
        Assert.Equal("Refused", rerun.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(runs.Calls);
    }

    [Fact]
    public void Comparison_marks_new_changed_same_and_resolved_problems_and_offers_older_closings()
    {
        var runs = new FakeRuns();
        var closing = Pin(1, 1, RunStatuses.Ok) with { IsClosingWeek = true, IsPeriodClose = true, Period = "2026/10" };
        runs.PinRows.AddRange([Pin(30, 3, RunStatuses.Blocked), Pin(20, 2, RunStatuses.Ok), .. Enumerable.Range(0, RunApi.Pins).Select(n => Pin(100 + n, 1, RunStatuses.Ok)), closing]);
        runs.IssueRows.AddRange([
            new RunIssueRow(1, 30, "Koszt bez WP", CheckLevel.Error, "E1", "bez WP", 100m, 3),
            new RunIssueRow(2, 30, "Koszt bez WP", CheckLevel.Error, "E2", "bez WP", 50m, 3),
            new RunIssueRow(3, 30, "Data spoza okresu", CheckLevel.Warning, "E3", "data", 10m, 3),
            new RunIssueRow(4, 20, "Koszt bez WP", CheckLevel.Error, "E1", "bez WP", 100m, 3),
            new RunIssueRow(5, 20, "Data spoza okresu", CheckLevel.Warning, "E3", "data", 7m, 3),
            new RunIssueRow(6, 20, "Kurs CAS", CheckLevel.Error, "2026/10", "brak kursu", null, 3),
            new RunIssueRow(7, 1, "Kurs CAS", CheckLevel.Error, "2026/10", "brak kursu", null, 3),
        ]);
        var api = new RunApi(() => runs, start => start());

        var view = api.View("M28", null);
        var cmp = view.Comparison!;
        Assert.Equal(20, cmp.Base.PinId);
        Assert.Equal(["same", "new", "changed"], view.Problems.Select(p => p.Change));
        Assert.Equal(7m, view.Problems.Single(p => p.Change == "changed").Before);
        Assert.Equal((1, 1, 1, 1), (cmp.New, cmp.Same, cmp.Changed, cmp.ResolvedCount));
        Assert.Equal("Kurs CAS", Assert.Single(cmp.Resolved).Check);
        var wp = cmp.Checks.Single(c => c.Check == "Koszt bez WP");
        Assert.Equal((2, 1, 1, 0, 150m, 100m), (wp.Now, wp.Before, wp.New, wp.Resolved, wp.AmountNow, wp.AmountBefore));
        Assert.Equal(3, view.ProblemTotal);
        // Do wyboru: wcześniejsze z ostatnich Pins i zamknięcie starszego okresu; wybór spoza programu – NotFound; 0 – bez porównania.
        Assert.Contains(view.CompareOptions!, p => p.PinId == 1);
        Assert.DoesNotContain(view.CompareOptions!, p => p.PinId == 30);
        Assert.Equal(1, api.View("M28", null, 1).Comparison!.Base.PinId);
        Assert.Null(api.View("M28", null, 0).Comparison);
        Assert.All(api.View("M28", null, 0).Problems, p => Assert.Null(p.Change));
        Assert.Equal("NotFound", Assert.Throws<BridgeException>(() => api.View("M28", null, 999)).Code);
    }
}
