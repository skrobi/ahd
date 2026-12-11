using System.Text.Json;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Programy jako ekran webowy: lista, ekran programu (przegląd, raporty, foldery), wskaźniki i statusy.</summary>
public class ProjectsApiTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1));

    private static ProjectInfo Project(string code, string type) => new(1, 1, code, $"Program {code}", type, At, "u");

    private static RunPinRow Run(string status, int errors, int warnings) =>
        new(10, 5, "2026-T48", "M28", 3, At, "u", status == RunStatuses.Running ? null : At.AddMinutes(4), status, null, null, null, null, errors, warnings, "3 reguły ERROR", null);

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    private static IndicatorsPayload Payload() => new("2026-T48 #3", RunStatuses.Ok, At,
        [new ProjectStatusChip("rabit", "Dane RABIT", "", "neutral")],
        ProjectIndicators.Kpis(new StructureSummary(3, 2, 1000, 500, null, null, 0, 0, Acwp: 250), null, "PLN", ProjectSettings.DefaultActualsAmount, null, null),
        new ProjectStructureStats(3, 2, 0, 0, null, null));

    private static SavedIndicators Saved(long pinId) => new(pinId, At.AddMinutes(5), "PZL\\analityk", JsonSerializer.Serialize(Payload()));

    private static ProjectOverview Overview(string code) => new(code, "Program", ProjectTypes.Cas, "CAS Compliance", At, "u", null,
        "Wszystkie etapy zakończone (3 z 3).", ProjectOverviewService.View(Saved(10), null), true, new ProjectFoldersView("x", "x", "ok", "ok", "it"), At);

    [Fact]
    public void Entry_has_type_label_folder_and_last_run()
    {
        var withRun = ProjectsApi.Entry(Project("M28", ProjectTypes.Cas), Run(RunStatuses.Errors, 3, 5), @"\\s\Projekty\M28");
        var running = ProjectsApi.Entry(Project("S70", ProjectTypes.Sac), Run(RunStatuses.Running, 0, 0), "x");
        var none = ProjectsApi.Entry(Project("BH", ProjectTypes.Internal), null, "x");

        Assert.Equal(("CAS Compliance", @"\\s\Projekty\M28"), (withRun.TypeLabel, withRun.Folder));
        Assert.Equal((3, 5, false, "3 reguły ERROR"), (withRun.LastRun!.Errors, withRun.LastRun.Warnings, withRun.LastRun.Running, withRun.LastRun.Summary));
        Assert.True(running.LastRun!.Running);
        Assert.Null(none.LastRun);
    }

    [Fact]
    public async Task Bridge_list_and_program_screen_without_classic_screen()
    {
        var deleted = new List<string>();
        var reports = new List<(string, string)>();
        Action<string>? finished = null;
        Action<string>? saved = null;
        var api = new ProjectsApi(
            () => [ProjectsApi.Entry(Project("M28", ProjectTypes.Cas), null, "x")],
            code =>
            {
                deleted.Add(code);
                return code == "S70" ? "Przebieg programu S70 trwa – usuń program po jego zakończeniu." : null;
            },
            (code, _) => code == "M28" ? Overview(code) : null,
            (code, report) =>
            {
                reports.Add((code, report));
                return new ProjectActionResult(true, "Zapisano", @"C:\r.xlsx");
            },
            code => new ProjectActionResult(true, $"Utworzono foldery {code}"),
            handler => finished = handler,
            handler => saved = handler);
        var router = new BridgeRouter(ModuleKeys.Projects);
        api.Register(router);
        string? sent = null;
        router.Send = m => sent = m;

        var list = (await Call(router, "Projects.GetList")).GetProperty("result");
        var ok = await Call(router, "Projects.Delete", """{"code":" M28 "}""");
        var refused = await Call(router, "Projects.Delete", """{"code":"S70"}""");
        var overview = (await Call(router, "Projects.GetOverview", """{"code":"M28"}""")).GetProperty("result");
        var missing = await Call(router, "Projects.GetOverview", """{"code":"XX"}""");
        var report = (await Call(router, "Projects.ExportReport", """{"code":"M28","report":"casCosts"}""")).GetProperty("result");
        var badReport = await Call(router, "Projects.ExportReport", """{"code":"M28","report":"sql"}""");
        var folders = (await Call(router, "Projects.CreateFolders", """{"code":"M28"}""")).GetProperty("result");
        var classic = await Call(router, "Projects.OpenClassic", """{"code":"M28","tab":"structure"}""");   // „Klasyczny ekran” usunięty
        var empty = await Call(router, "Projects.Delete", """{"code":""}""");
        finished!("M28");

        Assert.Equal("CAS Compliance", list[0].GetProperty("typeLabel").GetString());
        Assert.True(ok.GetProperty("ok").GetBoolean());
        Assert.Equal(["M28", "S70"], deleted);
        Assert.Equal("Refused", refused.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("ACWP", overview.GetProperty("indicators").GetProperty("kpis")[2].GetProperty("tiles")[1].GetProperty("label").GetString());
        Assert.Equal("2026-T48 #3", overview.GetProperty("indicators").GetProperty("runLabel").GetString());
        Assert.Equal("Wszystkie etapy zakończone (3 z 3).", overview.GetProperty("stage").GetString());
        Assert.True(overview.GetProperty("hasBurdenReport").GetBoolean());
        Assert.Equal("NotFound", missing.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(@"C:\r.xlsx", report.GetProperty("path").GetString());
        Assert.Equal([("M28", "casCosts")], reports);
        Assert.Equal(BridgeErrorCodes.InvalidParams, badReport.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("Utworzono foldery M28", folders.GetProperty("message").GetString());
        Assert.Equal(BridgeErrorCodes.UnknownMethod, classic.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, empty.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Projects.RunFinished", sent);
        saved!("M28");
        Assert.Contains("Projects.IndicatorsSaved", sent);
    }

    [Fact]
    public void Saved_indicators_read_back_with_note_when_newer_run_is_open()
    {
        var finished = Run(RunStatuses.Ok, 0, 0);                   // PinId 10 – ten z zapisem
        var newer = Run(RunStatuses.Running, 0, 0) with { PinId = 11, PinNo = 4 };
        var stopped = Run(RunStatuses.Blocked, 1, 0) with { PinId = 11, PinNo = 4 };

        var same = ProjectOverviewService.View(Saved(10), finished)!;
        var running = ProjectOverviewService.View(Saved(10), newer)!;
        var blocked = ProjectOverviewService.View(Saved(10), stopped)!;

        Assert.Equal((10L, "2026-T48 #3", RunStatuses.Ok, @"PZL\analityk"), (same.PinId, same.RunLabel, same.RunStatus, same.SavedBy));
        Assert.Equal(Payload().Kpis.SelectMany(g => g.Tiles).Select(t => (t.Label, t.Value, t.Pending)), same.Kpis.SelectMany(g => g.Tiles).Select(t => (t.Label, t.Value, t.Pending)));
        Assert.Equal((3, 2), (same.Structure.Wps, same.Structure.Cams));
        Assert.Null(same.Note);
        Assert.Contains("nie zakończył", running.Note);
        Assert.Contains("2026-T48 #3", running.Note);
        Assert.Contains("nie zakończył", blocked.Note);
        Assert.Null(ProjectOverviewService.View(null, finished));                                        // brak zakończonego przebiegu
        Assert.Null(ProjectOverviewService.View(new SavedIndicators(10, At, "u", "{zepsute"), finished)); // zapis nieczytelny – jak brak
    }

    [Fact]
    public void Only_finished_runs_save_indicators_and_stage_says_where_the_run_is()
    {
        Assert.True(ProjectOverviewService.IsFinished(RunStatuses.Ok));
        Assert.True(ProjectOverviewService.IsFinished(RunStatuses.Warnings));
        Assert.True(ProjectOverviewService.IsFinished(RunStatuses.Errors));
        Assert.All(new[] { RunStatuses.Running, RunStatuses.NeedsAction, RunStatuses.Blocked, RunStatuses.Failed, RunStatuses.Abandoned },
            status => Assert.False(ProjectOverviewService.IsFinished(status)));

        static RunStepRow Step(int no, string name, string status) => new(10, no, name, name, status, null, null, null, 0, 0, null);
        Assert.Null(ProjectOverviewService.Stage([]));
        Assert.Equal("Etap 2 z 3 „Zatwierdzenie ETC” – czeka na decyzję. Zrobione 1 z 3.", ProjectOverviewService.Stage(
            [Step(1, "Import", RunStepStatuses.Done), Step(2, "Zatwierdzenie ETC", RunStepStatuses.NeedsAction), Step(3, "Zamknięcie", RunStepStatuses.Waiting)]));
        Assert.Equal("Etap 3 z 3 „Zamknięcie” – w toku. Zrobione 2 z 3.", ProjectOverviewService.Stage(
            [Step(1, "Import", RunStepStatuses.Done), Step(2, "Walidacja", RunStepStatuses.Done), Step(3, "Zamknięcie", RunStepStatuses.Running)]));
        Assert.Equal("Wszystkie etapy zakończone (2 z 2).", ProjectOverviewService.Stage([Step(1, "Import", RunStepStatuses.Done), Step(2, "Walidacja", RunStepStatuses.Done)]));
    }

    [Fact]
    public void Indicators_show_acwp_source_or_reason_and_pending_ev()
    {
        var summary = new StructureSummary(3, 2, 1200.5m, 500, null, null, 0, 0, Acwp: 250, AcwpWithoutWp: 10, AcwpOutside: 5, Bac: 9000);
        var field = ProjectSettings.DefaultActualsAmount;

        var approved = ProjectIndicators.Kpis(summary, null, "PLN", field, new ApprovedActuals("2026-T48", 4, At, "u", null), null);
        var error = ProjectIndicators.Kpis(summary, "koszty (ACWP) niedostępne: brak procedury", "PLN", field, null, null);
        var cas = ProjectIndicators.Kpis(summary, null, "USD", field, null, "koszt po narzutach CAS");

        var financial = approved[2].Tiles;
        Assert.Equal(["Operational EV", "Materials", "Financial EV"], approved.Select(g => g.Name));
        Assert.Contains("2026-T48 #4", financial.Single(t => t.Label == "ACWP").Hint);
        Assert.Contains("15", financial.Single(t => t.Label == "Koszt bez WP").Value);
        Assert.All(financial.Where(t => t.Label is "BCWS" or "CPI"), t => Assert.True(t.Pending));
        Assert.True(error[2].Tiles.Single(t => t.Label == "ACWP").Pending);
        Assert.Equal("koszt po narzutach CAS", cas[2].Tiles.Single(t => t.Label == "ACWP").Hint);
    }

    [Fact]
    public void Statuses_mark_unapproved_costs_missing_production_and_currency_problems()
    {
        var field = ProjectSettings.DefaultActualsAmount;
        var production = new ProductionData(new Dictionary<string, ProductionValues>(), At, Error: "Brak połączenia z PZLPROD");

        var statuses = ProjectOverviewService.Statuses(null, null, new ActualsFreshness([]), production, field, null, "PLN i USD");
        var failed = ProjectOverviewService.Statuses(null, "koszty niedostępne", new ActualsFreshness([]), production, field, null, null);

        Assert.Equal(["structure", "rabit", "production", "currency"], statuses.Select(s => s.Key));
        Assert.Equal(["warning", "warning", "warning", "warning"], statuses.Select(s => s.Tone));   // niezatwierdzone, brak plików, brak produkcji, kilka walut
        Assert.Equal("error", failed[0].Tone);
        Assert.Equal("Produkcja: brak danych", statuses[2].Text);
    }
}
