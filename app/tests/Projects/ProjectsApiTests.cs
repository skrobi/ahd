using System.Text.Json;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Programy jako ekran webowy: lista, ekran programu (przegląd, raporty, foldery), przejścia do stron WPF, wskaźniki i statusy.</summary>
public class ProjectsApiTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1));

    private static ProjectInfo Project(string code, string type) => new(1, 1, code, $"Program {code}", type, At, "u");

    private static RunPinRow Run(string status, int errors, int warnings) =>
        new(10, 5, "2026-T48", "M28", 3, At, "u", status == RunStatuses.Running ? null : At.AddMinutes(4), status, null, null, null, null, errors, warnings, "3 reguły ERROR", null);

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    private static ProjectOverview Overview(string code) => new(code, "Program", ProjectTypes.Cas, "CAS Compliance", At, "u", null,
        [new ProjectStatusChip("rabit", "Dane RABIT", "", "neutral")],
        ProjectIndicators.Kpis(new StructureSummary(3, 2, 1000, 500, null, null, 0, 0, Acwp: 250), null, "PLN", ProjectSettings.DefaultActualsAmount, null, null),
        new ProjectStructureStats(3, 2, 0, 0, null, null), true, new ProjectFoldersView("x", "x", "ok", "ok", "it"), At);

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
    public async Task Bridge_list_program_screen_and_classic_tabs()
    {
        var deleted = new List<string>();
        var opened = new List<(string, int)>();
        var reports = new List<(string, string)>();
        var wizard = 0;
        Action<string>? finished = null;
        var api = new ProjectsApi(
            () => [ProjectsApi.Entry(Project("M28", ProjectTypes.Cas), null, "x")],
            code =>
            {
                deleted.Add(code);
                return code == "S70" ? "Przebieg programu S70 trwa – usuń program po jego zakończeniu." : null;
            },
            code => code == "M28" ? Overview(code) : null,
            (code, report) =>
            {
                reports.Add((code, report));
                return new ProjectActionResult(true, "Zapisano", @"C:\r.xlsx");
            },
            code => new ProjectActionResult(true, $"Utworzono foldery {code}"),
            (code, tab) =>
            {
                opened.Add((code, tab));
                return Task.CompletedTask;
            },
            () =>
            {
                wizard++;
                return Task.CompletedTask;
            },
            handler => finished = handler);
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
        await Call(router, "Projects.OpenClassic", """{"code":"M28","tab":"structure"}""");
        await Call(router, "Projects.OpenClassic", """{"code":"M28","tab":"run"}""");
        var badTab = await Call(router, "Projects.OpenClassic", """{"code":"M28","tab":"reports"}""");
        var empty = await Call(router, "Projects.OpenClassic", """{"code":"","tab":"run"}""");
        await Call(router, "Projects.New");
        finished!("M28");

        Assert.Equal("CAS Compliance", list[0].GetProperty("typeLabel").GetString());
        Assert.True(ok.GetProperty("ok").GetBoolean());
        Assert.Equal(["M28", "S70"], deleted);
        Assert.Equal("Refused", refused.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("ACWP", overview.GetProperty("kpis")[2].GetProperty("tiles")[1].GetProperty("label").GetString());
        Assert.True(overview.GetProperty("hasBurdenReport").GetBoolean());
        Assert.Equal("NotFound", missing.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(@"C:\r.xlsx", report.GetProperty("path").GetString());
        Assert.Equal([("M28", "casCosts")], reports);
        Assert.Equal(BridgeErrorCodes.InvalidParams, badReport.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("Utworzono foldery M28", folders.GetProperty("message").GetString());
        Assert.Equal([("M28", 1), ("M28", 5)], opened);   // indeksy zakładek ProjectDetailView.xaml
        Assert.Equal(BridgeErrorCodes.InvalidParams, badTab.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, empty.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(1, wizard);
        Assert.Contains("Projects.RunFinished", sent);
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
