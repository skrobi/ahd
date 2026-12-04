using System.Collections.Concurrent;
using System.Text.Json;
using PzlEv.Modules.WebPreview.Models;
using PzlEv.Modules.WebPreview.Services;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.WebPreview;

/// <summary>Ekran demonstracyjny: dane, operacja w tle ze zdarzeniami, anulowanie, błąd oczekiwany.</summary>
public class PreviewApiTests
{
    private static (BridgeRouter Router, PreviewApi Api, ConcurrentQueue<JsonElement> Events) Create()
    {
        var router = new BridgeRouter("web-preview");
        var api = new PreviewApi(TimeSpan.FromMilliseconds(5));
        api.Register(router);
        var events = new ConcurrentQueue<JsonElement>();
        router.Send = message => events.Enqueue(JsonDocument.Parse(message).RootElement);
        return (router, api, events);
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    [Fact]
    public async Task Rows_have_all_statuses_as_camel_case_text()
    {
        var response = await Call(Create().Router, "Preview.GetRows");

        var rows = response.GetProperty("result").EnumerateArray().ToList();
        Assert.Equal(137, rows.Count);
        Assert.Equal(["error", "ok", "running", "warning"], rows.Select(r => r.GetProperty("status").GetString()).Distinct().Order());
        Assert.Equal(PreviewApi.Rows().Count, rows.Count);
    }

    [Fact]
    public async Task Task_reports_progress_then_completion()
    {
        var (router, api, events) = Create();

        var start = await Call(router, "Preview.StartTask", """{"steps":3}""");
        await api.Completion;

        var taskId = start.GetProperty("result").GetProperty("taskId").GetString();
        var names = events.Select(e => e.GetProperty("event").GetString()).ToList();
        Assert.Equal(["Preview.Progress", "Preview.Progress", "Preview.Progress", "Preview.Completed"], names);
        Assert.All(events, e => Assert.Equal(taskId, e.GetProperty("payload").GetProperty("taskId").GetString()));
    }

    [Fact]
    public async Task Failing_step_sends_error_event()
    {
        var (router, api, events) = Create();

        await Call(router, "Preview.StartTask", """{"steps":5,"failAtStep":2}""");
        await api.Completion;

        var last = events.Last();
        Assert.Equal("Preview.Error", last.GetProperty("event").GetString());
        Assert.False(last.GetProperty("payload").GetProperty("cancelled").GetBoolean());
    }

    [Fact]
    public async Task Second_start_is_busy_and_cancel_stops_task()
    {
        var router = new BridgeRouter("web-preview");
        var api = new PreviewApi(TimeSpan.FromSeconds(10));
        api.Register(router);
        var events = new ConcurrentQueue<string>();
        router.Send = events.Enqueue;

        var start = await Call(router, "Preview.StartTask", """{"steps":3}""");
        var busy = await Call(router, "Preview.StartTask", """{"steps":3}""");
        var taskId = start.GetProperty("result").GetProperty("taskId").GetString();
        var cancel = await Call(router, "Preview.CancelTask", $$"""{"taskId":"{{taskId}}"}""");
        await api.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("Busy", busy.GetProperty("error").GetProperty("code").GetString());
        Assert.True(cancel.GetProperty("result").GetBoolean());
        Assert.Contains("\"cancelled\":true", events.Last());
    }

    [Theory]
    [InlineData("""{"steps":0}""")]
    [InlineData("""{"steps":51}""")]
    public async Task Steps_out_of_range_are_invalid(string parameters)
    {
        var response = await Call(Create().Router, "Preview.StartTask", parameters);

        Assert.Equal(BridgeErrorCodes.InvalidParams, response.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Fail_returns_expected_error()
    {
        var response = await Call(Create().Router, "Preview.Fail");

        Assert.Equal("DemoError", response.GetProperty("error").GetProperty("code").GetString());
    }
}
