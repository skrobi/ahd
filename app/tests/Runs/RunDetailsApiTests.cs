using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Models;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Runs;

/// <summary>Szczegóły przebiegu programu na ekranie webowym (RunDetailsApi): macierz, wyniki reguł wiersz po wierszu, linie, zamknięcie, estymacje CAM.</summary>
public sealed class RunDetailsApiTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    private static RunPinRow Pin(long id, string project = "P1", long? frozen = null) =>
        new(id, 1, $"R-{project}-2026-11-T47", project, (int)id, At.AddHours(id), "u", At.AddHours(id + 1), RunStatuses.Errors, null, 10, null, null, 1, 0, "ok", null,
            Period: "2026-11", FrozenPinId: frozen, FrozenAt: frozen is null ? null : At, FrozenBy: frozen is null ? null : "fin");

    private static readonly RunRuleColumn[] Columns = [new("ElementWBS", false), new("Kwota", true), new(RunRules.DictionaryColumn, false), new(RunRules.FilterColumn, false)];

    private static RunIssueRow Issue(long id, long pin, string check, CheckLevel level, string wbs, decimal amount) =>
        new(id, pin, check, level, wbs, $"{check}: {wbs}", amount, 2, RunRules.Details(Columns, [wbs, amount, "WP i CAM", wbs]));

    private static readonly RunStepRow[] StepsOf2 =
    [
        new(2, 1, "Przypięcie", RunActions.Pin, RunStepStatuses.Done, At, At, "u", 0, 0, null),
        new(2, 2, "Kontrole", RunActions.Checks, RunStepStatuses.Failed, At, At, "u", 1, 0, null),
        new(2, 3, "Zatwierdzenie ETC", RunActions.ApproveEtc, RunStepStatuses.NeedsAction, At, null, null, 0, 0, null),
    ];

    private sealed class Cams : ICamReview
    {
        public List<string> Decisions { get; } = [];

        public CamReviewItem Item { get; set; } = new("P1", "WP-1", "2026-11", "WP 1", "C1", true, CamStatuses.Sent, 10, 100, "PLN", null, "bo tak", null, At, "cam", null, null, At);

        public CamCycle Cycle(DateOnly day, bool weekly = false) => throw new NotSupportedException();

        public CamCycle CycleOf(string code) => new(code, null);

        public CamReview Program(string project, CamCycle cycle) => new(cycle, [Item]);

        public IReadOnlyList<CamReviewItem> Saved(string project, string period) => [];

        public CamDecision Approve(CamReviewItem item)
        {
            Decisions.Add("approve " + item.Wp);
            Item = item with { Status = CamStatuses.Approved };
            return new CamDecision(true, "Zatwierdzono", Item);
        }

        public CamDecision Return(CamReviewItem item, string note)
        {
            Decisions.Add("return " + note);
            return new CamDecision(true, "Zwrócono");
        }

        public CamDecision Reopen(CamReviewItem item, string comment) => new(true, "Otwarto");

        public CamNotifyResult Notify(string project, CamCycle cycle, long? pinId, bool resend)
        {
            Notified.Add(resend);
            return new([], []);
        }

        public IReadOnlyList<CamNotification> Notifications(string project, string cycle) => [];

        public List<bool> Notified { get; } = [];

        public CamReviewDetail? Detail(CamReviewItem item) =>
            new([new CamReviewLine('H', 2027, 90, 100), new CamReviewLine('M', 2027, null, 50)], new DateOnly(2027, 1, 1), new DateOnly(2027, 6, 30), "bo tak",
                [new CamReviewEvent(At, "cam", CamStatuses.Sent, "wysłana do Finansów", "bo tak")]);

        public CamDecision Correct(CamReviewItem item, IReadOnlyList<CamReviewLine> lines, string comment)
        {
            Decisions.Add($"correct {item.Wp} {string.Join(",", lines.Select(l => $"{l.Kind}{l.Year}={l.Value}"))} {comment}");
            Item = item with { Status = CamStatuses.Approved };
            return new CamDecision(true, "Poprawiono", Item);
        }

        public CamDecision NewRound(string project, CamCycle cycle, string comment)
        {
            Decisions.Add($"round {cycle.Period} {comment}");
            return new CamDecision(true, "Nowa runda: do CAM-ów wróciło 1 estymacji.");
        }
    }

    private static RunDetailsApi Api(RunPinRow[]? pins = null, Cams? cams = null, List<string>? reopened = null, bool running = false,
        Func<string, string, string?>? save = null) =>
        new(new RunDetailsData(
            (project, count) => (pins ?? [Pin(2), Pin(1)]).Where(p => p.Project == project).Take(count).ToList(),
            id => (pins ?? [Pin(2), Pin(1)]).Append(Pin(9, "OTHER")).FirstOrDefault(p => p.PinId == id),
            id => id == 2 ? StepsOf2 : [],
            id => id switch
            {
                2 => [Issue(1, 2, "Brak WP", CheckLevel.Error, "A.1", 100m), Issue(2, 2, "Brak WP", CheckLevel.Error, "A.2", 50m)],
                1 => [Issue(3, 1, "Brak WP", CheckLevel.Error, "A.1", 100m)],
                _ => [],
            },
            _ => new RunDefinition("STD", "", [new RunStepDefinition(3, "Zatwierdzenie ETC", RunActions.ApproveEtc, "", true, [], "Finanse", Notify: true)]),
            _ => "Przebieg: „STD”",
            () => [new RunRule("Brak WP", CheckLevel.Error, true, "SELECT 1", Description: "Koszty bez WP")],
            pin => $"Uruchomienie {pin.PinNo}",
            (_, _) => null,
            code => [new JournalEntry(1, At, "u", "Przebiegi", code, "Start")],
            (_, _) => ["51105550"],
            (scope, _, _, top) => new RunActualsLines([new("A.1", "51105550", 2026, 11, "f.xlsx", 3, null, 100m, null, null, null, null, null, null, null, null, null, null)], 7, 300m),
            _ => running,
            (project, pin, comment) =>
            {
                reopened?.Add($"{project} {pin} {comment}");
                return Task.FromResult<string?>(null);
            },
            _ => "2026-11",
            () => cams), save);

    [Fact]
    public void Details_have_matrix_of_recent_runs_steps_log_and_reopen_only_for_frozen_pin()
    {
        var view = Api().Details(new RunDetailsRequest("P1"));

        Assert.Equal(2, view.PinId);
        Assert.Equal([1L, 2L], view.MatrixColumns.Select(c => c.PinId));   // od najstarszego
        var row = Assert.Single(view.Matrix, r => r.Check == "Brak WP");
        Assert.Equal(["1 ERROR", "2 ERROR"], row.Cells.Select(c => c.Text));
        Assert.Equal("error", row.Cells[0].Level);
        Assert.Equal("Finanse", view.Steps.Single(s => s.No == 3).Description);
        Assert.Equal("Start", Assert.Single(view.Log).Message);
        Assert.False(view.CanReopen);

        var frozen = Api(pins: [Pin(2, frozen: 2)]).Details(new RunDetailsRequest("P1", 2));
        Assert.True(frozen.CanReopen);
    }

    [Fact]
    public void Foreign_pin_is_not_found()
    {
        Assert.Equal("NotFound", Assert.Throws<BridgeException>(() => Api().Details(new RunDetailsRequest("P1", 9))).Code);
        Assert.Equal("NotFound", Assert.Throws<BridgeException>(() => Api().Rule(new RunRuleRequest("P1", 9, 2, "Brak WP"))).Code);
    }

    [Fact]
    public void Rule_result_row_by_row_with_actions_and_lines()
    {
        var api = Api();

        var rules = api.StepResults(new RunStepResultsRequest("P1", 2, 2));
        Assert.Equal(("Brak WP", "error", 2), (rules[0].Name, rules[0].Level, rules[0].Problems));

        var rule = api.Rule(new RunRuleRequest("P1", 2, 2, "Brak WP"));
        Assert.Equal("Koszty bez WP", rule.Context);
        Assert.Equal(["ElementWBS", "Kwota"], rule.Columns);   // bez Slownik i Filtr
        Assert.Equal(["Kwota"], rule.Numeric);
        Assert.Equal(2, rule.Rows.Count);
        Assert.Equal(["A.1"], rule.Rows[0].Changes!.WbsElements!);
        Assert.Equal(("WP i CAM", "A.1"), (rule.Rows[0].Fix!.Dictionary, rule.Rows[0].Fix!.Filter));

        var lines = api.Lines(new RunLinesRequest("P1", 2, 2, "Brak WP", 0));
        Assert.Contains("7 linii", lines.Title);
        Assert.Equal("2026/11", Assert.Single(lines.Lines).Period);

        Assert.Equal("Stale", Assert.Throws<BridgeException>(() => api.Lines(new RunLinesRequest("P1", 2, 2, "Brak WP", 5))).Code);
        Assert.Equal("Stale", Assert.Throws<BridgeException>(() => api.Rule(new RunRuleRequest("P1", 2, 2, "Inna"))).Code);

        var cell = api.Cell(new RunCellRequest("P1", 1, "Brak WP"));
        Assert.Equal("ERROR", Assert.Single(cell.Issues).Level);
    }

    [Fact]
    public void Export_writes_result_and_lines_or_reports_cancel()
    {
        Assert.Equal("Unavailable", Assert.Throws<BridgeException>(() => Api().Export(new RunExportRequest("P1", 2, 2, "Brak WP", 0))).Code);
        Assert.False(Api(save: (_, _) => null).Export(new RunExportRequest("P1", 2, 2, "Brak WP", 0)).Done);

        var path = Path.Combine(Path.GetTempPath(), $"pzlev-{Guid.NewGuid():N}.xlsx");
        try
        {
            var result = Api(save: (_, _) => path).Export(new RunExportRequest("P1", 2, 2, "Brak WP", 0));
            Assert.True(result.Done);
            using var workbook = new ClosedXML.Excel.XLWorkbook(path);
            Assert.Equal(["Wynik", "Linie ACTUALS", "Opis"], workbook.Worksheets.Select(w => w.Name));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Reopen_needs_frozen_pin_comment_and_idle_program()
    {
        var reopened = new List<string>();

        Assert.Equal("Refused", (await Assert.ThrowsAsync<BridgeException>(() => Api(reopened: reopened).Reopen(new RunReopenRequest("P1", 2, "x")))).Code);
        var frozen = new[] { Pin(2, frozen: 2) };
        Assert.Equal(BridgeErrorCodes.InvalidParams,
            (await Assert.ThrowsAsync<BridgeException>(() => Api(pins: frozen).Reopen(new RunReopenRequest("P1", 2, " ")))).Code);
        Assert.Equal("Refused", (await Assert.ThrowsAsync<BridgeException>(() => Api(pins: frozen, running: true).Reopen(new RunReopenRequest("P1", 2, "korekta")))).Code);

        var result = await Api(pins: frozen, reopened: reopened).Reopen(new RunReopenRequest("P1", 2, " korekta "));
        Assert.True(result.Started);
        Assert.Equal(["P1 2 korekta"], reopened);
    }

    [Fact]
    public async Task Cam_review_decides_only_on_waiting_step_of_latest_run_with_current_version()
    {
        var cams = new Cams();
        var api = Api(cams: cams);
        var router = new BridgeRouter(ModuleKeys.Projects);
        api.Register(router);

        var view = api.Cam(new RunCamRequest("P1", 2, 3), null);
        Assert.True(view.Editable);
        Assert.Equal((1, 1), (view.Required, view.Sent));
        Assert.NotNull(view.Notify);   // etap z powiadomieniem CAM-ów

        Assert.Equal(BridgeErrorCodes.InvalidParams, Assert.Throws<BridgeException>(() => api.Cam(new RunCamRequest("P1", 2, 2), null)).Code);   // nie ETC
        Assert.False(Api(pins: [Pin(3), Pin(2)], cams: cams).Cam(new RunCamRequest("P1", 2, 3), null).Editable);   // nie najnowsze
        Assert.Equal("Unavailable", Assert.Throws<BridgeException>(() => Api().Cam(new RunCamRequest("P1", 2, 3), null)).Code);

        var stale = await Call(router, "Runs.CamDecision", """{"project":"P1","pinId":2,"stepNo":3,"wp":"WP-1","decision":"approve","note":null,"version":"2020-01-01T00:00:00+00:00"}""");
        Assert.Equal("Stale", stale.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(cams.Decisions);

        var version = System.Text.Json.JsonSerializer.Serialize(At);
        var approved = await Call(router, "Runs.CamDecision", $$"""{"project":"P1","pinId":2,"stepNo":3,"wp":"wp-1","decision":"approve","note":null,"version":{{version}}}""");
        Assert.Equal("Zatwierdzono", approved.GetProperty("result").GetProperty("message").GetString());
        Assert.Equal(["approve WP-1"], cams.Decisions);

        var refused = await Call(router, "Runs.CamDecision", $$"""{"project":"P1","pinId":2,"stepNo":3,"wp":"WP-1","decision":"return","note":"za mało","version":{{version}}}""");
        Assert.Equal("Refused", refused.GetProperty("error").GetProperty("code").GetString());   // już zatwierdzona
    }

    /// <summary>
    /// Szczegóły estymacji (wiersze lat, historia – kto i kiedy) – podgląd w każdym uruchomieniu; „Popraw i zatwierdź” i nowa runda – tylko
    /// gdy decyzje możliwe; komentarz nowej rundy wymagany, po niej ponowne powiadomienie CAM-ów.
    /// </summary>
    [Fact]
    public async Task Cam_detail_shows_history_and_finance_corrects_values_or_starts_a_new_round()
    {
        var cams = new Cams();
        var api = Api(cams: cams);
        var router = new BridgeRouter(ModuleKeys.Projects);
        api.Register(router);

        var detail = api.CamDetail(new RunCamDetailRequest("P1", 2, 3, "WP-1", "C1"));
        Assert.True(detail.CanCorrect);
        Assert.Equal(("H", "Godziny ETC", 2027, 100m), (detail.Lines[0].Kind, detail.Lines[0].Label, detail.Lines[0].Year, detail.Lines[0].Value));
        Assert.Equal(("M", "Materiały"), (detail.Lines[1].Kind, detail.Lines[1].Label));
        Assert.Equal(("cam", CamStatuses.Sent, "wysłana do Finansów"), (detail.History[0].By, detail.History[0].Status, detail.History[0].Summary));
        Assert.Equal("2027-01-01 – 2027-06-30", detail.Forecast);
        Assert.False(Api(pins: [Pin(3), Pin(2)], cams: cams).CamDetail(new RunCamDetailRequest("P1", 2, 3, "WP-1")).CanCorrect);   // nie najnowsze – podgląd
        Assert.Equal("NotFound", Assert.Throws<BridgeException>(() => api.CamDetail(new RunCamDetailRequest("P1", 2, 3, "WP-7"))).Code);

        var version = System.Text.Json.JsonSerializer.Serialize(At);
        var badKind = await Call(router, "Runs.CamDecision",
            $$"""{"project":"P1","pinId":2,"stepNo":3,"wp":"WP-1","decision":"correct","note":"korekta wg planu","version":{{version}},"cam":"C1","lines":[{"kind":"X","year":2027,"value":5}]}""");
        Assert.Equal(BridgeErrorCodes.InvalidParams, badKind.GetProperty("error").GetProperty("code").GetString());
        var corrected = await Call(router, "Runs.CamDecision",
            $$"""{"project":"P1","pinId":2,"stepNo":3,"wp":"WP-1","decision":"correct","note":"korekta wg planu","version":{{version}},"cam":"C1","lines":[{"kind":"H","year":2027,"value":120}]}""");
        Assert.Equal("Poprawiono", corrected.GetProperty("result").GetProperty("message").GetString());
        Assert.Equal(["correct WP-1 H2027=120 korekta wg planu"], cams.Decisions);

        var shortComment = await Call(router, "Runs.CamNewRound", """{"project":"P1","pinId":2,"stepNo":3,"comment":"krótko"}""");
        Assert.Equal(BridgeErrorCodes.InvalidParams, shortComment.GetProperty("error").GetProperty("code").GetString());
        var round = await Call(router, "Runs.CamNewRound", """{"project":"P1","pinId":2,"stepNo":3,"comment":"nowe założenia budżetu"}""");
        Assert.Equal("Nowa runda: do CAM-ów wróciło 1 estymacji. Powiadomienia e-mail: wysłane 0 z 0.", round.GetProperty("result").GetProperty("message").GetString());
        Assert.Equal("round 2026-11 nowe założenia budżetu", cams.Decisions[^1]);
        Assert.Equal([true], cams.Notified);                                                       // ponowna wysyłka – także do powiadomionych w cyklu

        var otherRouter = new BridgeRouter(ModuleKeys.Projects);
        Api(pins: [Pin(3), Pin(2)], cams: cams).Register(otherRouter);
        var refused = await Call(otherRouter, "Runs.CamNewRound", """{"project":"P1","pinId":2,"stepNo":3,"comment":"nowe założenia budżetu"}""");
        Assert.Equal("Refused", refused.GetProperty("error").GetProperty("code").GetString());     // nie najnowsze uruchomienie
    }

    private static async Task<System.Text.Json.JsonElement> Call(BridgeRouter router, string method, string parameters) =>
        System.Text.Json.JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;
}
