using System.Text.Json;
using PzlEv.Shared.Utils.Config;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Shared.Web;

/// <summary>Mostek ekran webowy ↔ C# (BridgeRouter): koperty, biała lista metod, błędy, anulowanie, zdarzenia.</summary>
public class BridgeRouterTests
{
    private sealed record Sum(int A, int B);

    private sealed record Total(int Value);

    private static BridgeRouter Router()
    {
        var router = new BridgeRouter("test");
        router.Register<Sum, Total>("Calc.Add", (p, _) => Task.FromResult(new Total(p.A + p.B)));
        router.Register("Calc.Fail", _ => Task.FromException<Total>(new BridgeException("Busy", "Operacja już trwa")));
        router.Register("Calc.Crash", _ => Task.FromException<Total>(new InvalidOperationException("tajny szczegół")));
        return router;
    }

    private static JsonElement Parse(string? json)
    {
        Assert.NotNull(json);
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public async Task Request_returns_result_in_camel_case_envelope()
    {
        var response = Parse(await Router().HandleAsync("""{"kind":"request","id":"r1","method":"Calc.Add","params":{"a":2,"b":3}}"""));

        Assert.Equal("response", response.GetProperty("kind").GetString());
        Assert.Equal("r1", response.GetProperty("id").GetString());
        Assert.True(response.GetProperty("ok").GetBoolean());
        Assert.Equal(5, response.GetProperty("result").GetProperty("value").GetInt32());
    }

    [Theory]
    [InlineData("""{"kind":"request","id":"r1","method":"Sql.Execute","params":{}}""", "UnknownMethod")]
    [InlineData("""{"kind":"request","id":"r1","method":"Calc.Add","params":{"a":"x"}}""", "InvalidParams")]
    [InlineData("""{"kind":"request","id":"r1","method":"Calc.Add","params":{"a":1,"b":2,"c":3}}""", "InvalidParams")]
    [InlineData("""{"kind":"request","id":"r1","method":"Calc.Add","params":null}""", "InvalidParams")]
    [InlineData("""{"kind":"request","id":"r1"}""", "BadRequest")]
    [InlineData("""{"kind":"other","id":"r1","method":"Calc.Add"}""", "BadRequest")]
    [InlineData("""nie json""", "BadRequest")]
    [InlineData("""{"kind":"request","id":"r1","method":"Calc.Fail"}""", "Busy")]
    public async Task Errors_are_responses_with_code(string message, string code)
    {
        var response = Parse(await Router().HandleAsync(message));

        Assert.False(response.GetProperty("ok").GetBoolean());
        Assert.Equal(code, response.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unexpected_exception_hides_details_from_screen()
    {
        var response = Parse(await Router().HandleAsync("""{"kind":"request","id":"r9","method":"Calc.Crash"}"""));

        var error = response.GetProperty("error");
        Assert.Equal(BridgeErrorCodes.Internal, error.GetProperty("code").GetString());
        Assert.DoesNotContain("tajny", error.GetProperty("message").GetString());
        Assert.Equal("r9", response.GetProperty("id").GetString());
    }

    [Fact]
    public async Task Cancel_message_cancels_running_call()
    {
        var router = new BridgeRouter("test");
        var started = new TaskCompletionSource();
        router.Register<int>("Long.Run", async ct =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return 1;
        });

        var call = router.HandleAsync("""{"kind":"request","id":"r1","method":"Long.Run"}""");
        await started.Task;
        Assert.Null(await router.HandleAsync("""{"kind":"cancel","id":"r1"}"""));

        var response = Parse(await call.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(BridgeErrorCodes.Cancelled, response.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public void Publish_sends_event_envelope_or_skips_when_not_connected()
    {
        var router = new BridgeRouter("test");
        router.Publish("Import.Progress", new { step = 1 });   // ekran niepodłączony – bez błędu

        string? sent = null;
        router.Send = message => sent = message;
        router.Publish("Import.Progress", new Total(7));

        var message = Parse(sent);
        Assert.Equal("event", message.GetProperty("kind").GetString());
        Assert.Equal("Import.Progress", message.GetProperty("event").GetString());
        Assert.Equal(7, message.GetProperty("payload").GetProperty("value").GetInt32());
    }

    [Theory]
    [InlineData("calc.add")]
    [InlineData("Calc")]
    [InlineData("Calc.Add.More")]
    [InlineData("Calc.Add()")]
    public void Method_names_must_be_area_dot_operation(string name)
    {
        Assert.Throws<ArgumentException>(() => new BridgeRouter("test").Register(name, _ => Task.FromResult(1)));
    }

    [Fact]
    public void Method_cannot_be_registered_twice()
    {
        var router = Router();
        Assert.Throws<InvalidOperationException>(() => router.Register("Calc.Fail", _ => Task.FromResult(1)));
    }

    [Fact]
    public async Task Common_methods_navigate_only_to_valid_module_keys()
    {
        var router = new BridgeRouter("web-preview");
        var navigated = new List<string>();
        // Usługi bez połączenia z bazą – App.GetInfo czyta tylko opisy.
        var services = new TestServices().App(Path.GetTempPath(), new SqlDatabase(new SqlSettings("s", "d", "FINOP", "PZLEV_"), "test"));
        CommonBridgeMethods.Register(router, services, "130.0", navigated.Add);

        var ok = Parse(await router.HandleAsync("""{"kind":"request","id":"r1","method":"Shell.Navigate","params":{"moduleKey":"import"}}"""));
        var bad = Parse(await router.HandleAsync("""{"kind":"request","id":"r2","method":"Shell.Navigate","params":{"moduleKey":"../x"}}"""));
        var info = Parse(await router.HandleAsync("""{"kind":"request","id":"r3","method":"App.GetInfo","params":null}"""));
        var log = Parse(await router.HandleAsync("""{"kind":"request","id":"r4","method":"App.Log","params":{"level":"error","message":"błąd ekranu"}}"""));

        Assert.True(ok.GetProperty("ok").GetBoolean());
        Assert.Equal(["import"], navigated);
        Assert.Equal(BridgeErrorCodes.InvalidParams, bad.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("web-preview", info.GetProperty("result").GetProperty("screen").GetString());
        Assert.Equal("130.0", info.GetProperty("result").GetProperty("webViewVersion").GetString());
        Assert.True(log.GetProperty("ok").GetBoolean());
    }
}
