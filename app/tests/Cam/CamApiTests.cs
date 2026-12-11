using System.Text.Json;
using PzlEv.Modules.Cam.Data;
using PzlEv.Modules.Cam.Models;
using PzlEv.Modules.Cam.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Cam;

/// <summary>Ekran webowy CAM: teksty i wyliczenia (CamScreen) i metody Cam.* na bazie (lista zadań, formularz, zapis, wyniki, postęp).</summary>
public sealed class CamApiTests : IDisposable
{
    private readonly TestServices _services = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pzlev-" + Guid.NewGuid().ToString("N"));
    private TestDatabase? _database;
    private readonly List<bool> _refreshes = [];

    public CamApiTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        _database?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>programs – szybka lista z programem PAF do doczytania (Pending), doczytane programy zapisane w programs.</summary>
    private sealed class Packages(List<bool>? refreshes = null, List<string>? programs = null) : ICamWorkPackages
    {
        public (IReadOnlyList<CamWorkPackage> Wps, IReadOnlyList<string> Pending) QuickWorkPackages(string cam, bool refresh = false)
        {
            IReadOnlyList<string> pending = programs is null ? [] : ["PAF"];
            return (programs is null ? WorkPackages(cam, refresh) : [CamEstimatesTests.Wp()], pending);
        }

        public IReadOnlyList<CamWorkPackage> ProgramWorkPackages(string cam, string project, bool refresh = false)
        {
            programs?.Add(project);
            return [CamEstimatesTests.Wp()];
        }

        public IReadOnlyList<CamPerson> Cams() => [new("0412", "Anna Nowak", "anna.nowak@pzl.pl")];

        public IReadOnlyList<CamWorkPackage> WorkPackages(string cam, bool refresh = false)
        {
            refreshes?.Add(refresh);
            return [CamEstimatesTests.Wp()];
        }

        public IReadOnlyList<CamWorkPackage> ProjectWorkPackages(string? project) => [CamEstimatesTests.Wp()];

        public string? ApplyEstimate(string project, string wp, decimal? etcHours, decimal? materialEtc, string? currency, DateOnly? forecastStart,
            DateOnly? forecastFinish, DateOnly? actualStart = null, DateOnly? actualFinish = null, decimal? otherEtc = null, decimal? materialOverheadEtc = null) => null;

        /// <summary>Zadania WP-1 (postęp z ostatniego zapisu); zapisany postęp – Saved.</summary>
        public List<CamTaskProgress> Saved { get; } = [];

        public IReadOnlyList<CamTask> Tasks(string project, string wp) =>
        [
            new(7, 1 + Saved.Count, "po:2", "Montaż kadłuba", true, "Montaż sekcji", 100, Saved.LastOrDefault()?.PercentComplete ?? 40, null, null, null,
                Saved.LastOrDefault()?.ActualFinish),
        ];

        public string? SaveTaskProgress(string project, string wp, IReadOnlyList<CamTaskProgress> progress)
        {
            if (progress.Any(p => p.Version != 1 + Saved.Count))
                return "zadanie zmienione w międzyczasie – odśwież zadania.";
            Saved.AddRange(progress);
            return null;
        }
    }

    private readonly List<string> _programs = [];

    private Packages? _packages;

    private BridgeRouter Router(bool lazy = false)
    {
        _database ??= new TestDatabase(presets: true);
        var packages = _packages = new Packages(_refreshes, lazy ? _programs : null);
        var service = new CamService(new SqlCamStore(_database.Sql), () => packages, _services.App(_root, _database.Sql));
        var router = new BridgeRouter(ModuleKeys.Cam);
        new CamApi(service).Register(router);
        return router;
    }

    private static async Task<JsonElement> Response(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        (await Response(router, method, parameters)).GetProperty("result");

    [Fact]
    public void Screen_texts_and_calculations_follow_the_estimate()
    {
        var wp = CamEstimatesTests.Wp();
        var estimate = CamEstimates.New(wp, "2026-10", new DateOnly(2026, 10, 20));
        var row = CamScreen.Row(new CamWorkItem(wp, estimate, CamEstimates.Checklist(wp, estimate)));
        Assert.Equal((CamStatuses.ToDo, "warn", "Uzupełnij", true, "PAF", "WP-1"), (row.Status, row.Tone, row.Action, row.ToDo, row.Project, row.Wp));
        Assert.StartsWith("WP-1 · PAF · produkcyjny (AHD)", row.Code);

        var calc = CamScreen.Calculate(wp, estimate, invalidValues: false);
        Assert.True(calc.FinishShifted);   // prognoza 2028-03-31 po baseline 2028-01-31
        Assert.Contains("Koniec po baseline (2028-01-31)", calc.FinishNote);
        Assert.Equal("", calc.Errors);
        Assert.Equal(5, calc.Summary.Count);
        Assert.Equal(estimate.Of(CamLineKinds.Hours).Select(l => l.Year), calc.HourCosts.Select(c => c.Year));
        Assert.StartsWith("Do wysłania brakuje: popraw wartości", CamScreen.Calculate(wp, estimate with { ForecastFinish = new DateOnly(2024, 1, 1) }, true).Errors);

        Assert.Equal(CamCurrency.Program, CamScreen.Currency([wp], null));
        Assert.Equal(CamCurrency.Pln, CamScreen.Currency([wp, CamEstimatesTests.Wp("WP-2", currency: "USD")], CamCurrency.Program));
        var results = CamScreen.Results([wp], CamScope.All, CamCurrency.Pln);
        Assert.Equal(["PAF", "Razem"], results.Rows.Select(r => r.Program));
        Assert.True(results.Rows[^1].IsTotal);
        Assert.Equal(8, results.Tiles.Count);
    }

    /// <summary>Cam.Load: „Odśwież” (refresh) – koszty i produkcja programów od nowa, wybór CAM-a – z wcześniejszego odczytu.</summary>
    [SqlFact]
    public async Task Load_reads_program_data_again_only_on_refresh()
    {
        var router = Router();
        await Call(router, "Cam.Load", """{"cam":"0412"}""");
        await Call(router, "Cam.Load", """{"cam":"0412","refresh":true}""");
        Assert.Equal([false, true], _refreshes);
        Assert.Single((await Call(router, "Cam.Worklist", """{"cam":" 0412 "}""")).GetProperty("rows").EnumerateArray());
    }

    /// <summary>Cam.Load – lista od razu, program bez kosztów i produkcji w Pending; Cam.LoadProgram doczytuje go raz; Cam.Open – najpierw doczytanie.</summary>
    [SqlFact]
    public async Task Load_lists_at_once_and_pending_program_is_loaded_once_or_before_opening()
    {
        static IEnumerable<string?> Pending(JsonElement list) => list.GetProperty("pending").EnumerateArray().Select(p => p.GetString());
        var router = Router(lazy: true);
        var list = await Call(router, "Cam.Load", """{"cam":"0412"}""");
        Assert.Equal(["PAF"], Pending(list));
        Assert.Single(list.GetProperty("rows").EnumerateArray());
        Assert.Empty(_programs);

        list = await Call(router, "Cam.LoadProgram", """{"cam":"0412","project":"PAF"}""");
        Assert.Empty(Pending(list));
        await Call(router, "Cam.LoadProgram", """{"cam":"0412","project":"PAF"}""");   // już doczytany – bez odczytu
        Assert.Equal(["PAF"], _programs);

        var again = Router(lazy: true);   // nowy ekran – program znów do doczytania; otwarcie WP doczytuje go najpierw
        await Call(again, "Cam.Load", """{"cam":"0412"}""");
        Assert.True((await Call(again, "Cam.Open", """{"cam":"0412","project":"PAF","wp":"WP-1"}""")).GetProperty("editable").GetBoolean());
        Assert.Equal(["PAF", "PAF"], _programs);
        Assert.Empty(Pending(await Call(again, "Cam.Worklist", """{"cam":"0412"}""")));
    }

    /// <summary>Cam.Tasks / Cam.SaveTasks – tylko przy otwartym formularzu WP; postęp przechodzi do struktury, konflikt wersji – odmowa.</summary>
    [SqlFact]
    public async Task Wp_tasks_are_read_and_progress_saved_for_open_form()
    {
        var router = Router();
        await Call(router, "Cam.Load", """{"cam":"0412"}""");
        const string wp = """{"cam":"0412","project":"PAF","wp":"WP-1"}""";
        Assert.Equal("Stale", (await Response(router, "Cam.Tasks", wp)).GetProperty("error").GetProperty("code").GetString());
        await Call(router, "Cam.Open", wp);

        var view = await Call(router, "Cam.Tasks", wp);
        var task = Assert.Single(view.GetProperty("tasks").EnumerateArray());
        Assert.Equal(("Montaż sekcji", 40m, true), (task.GetProperty("name").GetString(), task.GetProperty("percentComplete").GetDecimal(), task.GetProperty("onWp").GetBoolean()));
        Assert.Equal(CamEstimatesTests.Wp().BacHours, view.GetProperty("bacHours").GetDecimal());

        var saved = await Call(router, "Cam.SaveTasks",
            """{"cam":"0412","project":"PAF","wp":"WP-1","tasks":[{"taskId":7,"version":1,"percentComplete":100,"actualStart":null,"actualFinish":"2026-12-11"}]}""");
        Assert.True(saved.GetProperty("ok").GetBoolean(), saved.GetProperty("message").GetString());
        Assert.Equal(100m, saved.GetProperty("view").GetProperty("tasks")[0].GetProperty("percentComplete").GetDecimal());
        Assert.Equal(new DateOnly(2026, 12, 11), Assert.Single(_packages!.Saved).ActualFinish);

        var stale = await Call(router, "Cam.SaveTasks",
            """{"cam":"0412","project":"PAF","wp":"WP-1","tasks":[{"taskId":7,"version":1,"percentComplete":50,"actualStart":null,"actualFinish":null}]}""");
        Assert.False(stale.GetProperty("ok").GetBoolean());
        Assert.Contains("odśwież zadania", stale.GetProperty("message").GetString());
        Assert.True(!stale.TryGetProperty("view", out var view2) || view2.ValueKind == JsonValueKind.Null);
    }

    [SqlFact]
    public async Task Worklist_estimate_form_save_results_and_progress_through_bridge()
    {
        var router = Router();
        var start = await Call(router, "Cam.Get");
        Assert.True(start.GetProperty("available").GetBoolean());
        Assert.Equal("0412", start.GetProperty("cams")[0].GetProperty("code").GetString());

        Assert.Equal("Stale", (await Response(router, "Cam.Worklist", """{"cam":"0412"}""")).GetProperty("error").GetProperty("code").GetString());
        var list = await Call(router, "Cam.Load", """{"cam":"0412"}""");
        var row = Assert.Single(list.GetProperty("rows").EnumerateArray());
        Assert.Equal((CamStatuses.ToDo, "PAF", "WP-1"), (row.GetProperty("status").GetString(), row.GetProperty("project").GetString(), row.GetProperty("wp").GetString()));
        Assert.False(row.TryGetProperty("item", out _));

        Assert.Equal("NotFound", (await Response(router, "Cam.Open", """{"cam":"0412","project":"PAF","wp":"WP-9"}""")).GetProperty("error").GetProperty("code").GetString());
        var form = await Call(router, "Cam.Open", """{"cam":"0412","project":"PAF","wp":"WP-1"}""");
        Assert.True(form.GetProperty("editable").GetBoolean());
        Assert.Equal(9, form.GetProperty("context").GetArrayLength());
        var hours = form.GetProperty("hours").GetRawText();
        var materials = form.GetProperty("materials").GetRawText();

        string Draft(string finish, bool invalid, string? justification = null) =>
            $$"""{"forecastStart":"2025-03-03","forecastFinish":"{{finish}}","actualStart":null,"actualFinish":null,"justification":{{JsonSerializer.Serialize(justification)}},"hours":{{hours}},"materials":{{materials}},"invalidValues":{{(invalid ? "true" : "false")}}}""";
        string Request(string draft, bool? submit = null) =>
            $$"""{"cam":"0412","project":"PAF","wp":"WP-1","draft":{{draft}}{{(submit is { } s ? $",\"submit\":{(s ? "true" : "false")}" : "")}}}""";

        var calc = await Call(router, "Cam.Calculate", Request(Draft("2026-12-31", false)));
        Assert.Contains("godziny albo materiały w roku po prognozowanym końcu", calc.GetProperty("errors").GetString());
        Assert.False((await Call(router, "Cam.Save", Request(Draft("2028-03-31", true), false))).GetProperty("ok").GetBoolean());
        Assert.False((await Call(router, "Cam.Save", Request(Draft("2026-12-31", false), true))).GetProperty("ok").GetBoolean());

        var draft = await Call(router, "Cam.Save", Request(Draft("2028-03-31", false), false));
        Assert.True(draft.GetProperty("ok").GetBoolean(), draft.GetProperty("message").GetString());
        Assert.Equal(CamStatuses.Draft, draft.GetProperty("editor").GetProperty("status").GetString());
        var sent = await Call(router, "Cam.Save", Request(Draft("2028-03-31", false, "kooperant przejmuje część"), true));
        Assert.True(sent.GetProperty("ok").GetBoolean(), sent.GetProperty("message").GetString());
        Assert.False(sent.GetProperty("editor").GetProperty("editable").GetBoolean());
        Assert.Equal(2, sent.GetProperty("editor").GetProperty("history").GetArrayLength());

        list = await Call(router, "Cam.Worklist", """{"cam":"0412"}""");
        Assert.Equal(CamStatuses.Sent, list.GetProperty("rows")[0].GetProperty("status").GetString());

        var results = await Call(router, "Cam.Results", """{"cam":"0412","scope":"labor","currency":null}""");
        Assert.Equal(("labor", "program"), (results.GetProperty("scope").GetString(), results.GetProperty("currency").GetString()));
        Assert.Equal(2, results.GetProperty("data").GetProperty("rows").GetArrayLength());

        var progress = await Call(router, "Cam.Progress", """{"refresh":false}""");
        var total = progress.GetProperty("byProgram").EnumerateArray().Last();
        Assert.Equal("Razem", total.GetProperty("name").GetString());
        Assert.Equal(1, total.GetProperty("sent").GetInt32());
    }
}
