using System.Text.Json;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Lista Programy jako ekran webowy: wiersze z ostatnim przebiegiem, usunięcie z odmową, przejścia do stron WPF, zdarzenie przebiegu.</summary>
public class ProjectListApiTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1));

    private static ProjectInfo Project(string code, string type) => new(1, 1, code, $"Program {code}", type, At, "u");

    private static RunPinRow Run(string status, int errors, int warnings) =>
        new(10, 5, "2026-T48", "M28", 3, At, "u", status == RunStatuses.Running ? null : At.AddMinutes(4), status, null, null, null, null, errors, warnings, "3 reguły ERROR", null);

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    [Fact]
    public void Entry_has_type_label_folder_and_last_run()
    {
        var withRun = ProjectListApi.Entry(Project("M28", ProjectTypes.Cas), Run(RunStatuses.Errors, 3, 5), @"\\s\Projekty\M28");
        var running = ProjectListApi.Entry(Project("S70", ProjectTypes.Sac), Run(RunStatuses.Running, 0, 0), "x");
        var none = ProjectListApi.Entry(Project("BH", ProjectTypes.Internal), null, "x");

        Assert.Equal(("CAS Compliance", @"\\s\Projekty\M28"), (withRun.TypeLabel, withRun.Folder));
        Assert.Equal((3, 5, false, "3 reguły ERROR"), (withRun.LastRun!.Errors, withRun.LastRun.Warnings, withRun.LastRun.Running, withRun.LastRun.Summary));
        Assert.True(running.LastRun!.Running);
        Assert.Null(none.LastRun);
    }

    [Fact]
    public async Task Bridge_lists_deletes_with_refusal_opens_and_reports_finished_runs()
    {
        var deleted = new List<string>();
        var opened = new List<string>();
        var wizard = 0;
        Action<string>? finished = null;
        var api = new ProjectListApi(
            () => [ProjectListApi.Entry(Project("M28", ProjectTypes.Cas), null, "x")],
            code =>
            {
                deleted.Add(code);
                return code == "S70" ? "Przebieg programu S70 trwa – usuń program po jego zakończeniu." : null;
            },
            code =>
            {
                opened.Add(code);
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
        var empty = await Call(router, "Projects.Open", """{"code":""}""");
        await Call(router, "Projects.Open", """{"code":"M28"}""");
        await Call(router, "Projects.New");
        finished!("M28");

        Assert.Equal("CAS Compliance", list[0].GetProperty("typeLabel").GetString());
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("lastRun").ValueKind);
        Assert.True(ok.GetProperty("ok").GetBoolean());
        Assert.Equal(["M28", "S70"], deleted);
        Assert.Equal("Refused", refused.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("trwa", refused.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, empty.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(["M28"], opened);
        Assert.Equal(1, wizard);
        Assert.Contains("Projects.RunFinished", sent);
    }
}
