using System.Text.Json;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Shared.Web;

/// <summary>Jedno okno z ekranami wszystkich modułów: wiadomość trafia do routera modułu z koperty („screen”), router tworzony raz.</summary>
public class ScreenDispatcherTests
{
    private static JsonElement Parse(string? json)
    {
        Assert.NotNull(json);
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public async Task Message_goes_to_router_of_its_screen_and_unknown_screen_is_refused()
    {
        var created = new List<string>();
        var sent = new List<string>();
        var dispatcher = new ScreenDispatcher(screen =>
        {
            if (screen is not ("projects" or "dictionaries" or ScreenDispatcher.ShellScreen))
                return null;
            created.Add(screen);
            var router = new BridgeRouter(screen);
            // Ta sama metoda w dwóch modułach – każdy moduł ma własną białą listę.
            router.Register("Dictionaries.Get", _ => Task.FromResult(screen));
            return router;
        }, sent.Add);

        var projects = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r1","screen":"projects","method":"Dictionaries.Get","params":null}"""));
        var global = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r2","screen":"dictionaries","method":"Dictionaries.Get","params":null}"""));
        var again = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r3","screen":"projects","method":"Dictionaries.Get","params":null}"""));
        var unknown = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r4","screen":"cam","method":"Dictionaries.Get","params":null}"""));
        var missing = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r5","method":"Dictionaries.Get","params":null}"""));
        var bad = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r6","screen":"../x","method":"Dictionaries.Get","params":null}"""));
        var cancel = await dispatcher.HandleAsync("""{"kind":"cancel","id":"r7","screen":"cam"}""");

        Assert.Equal("projects", projects.GetProperty("result").GetString());
        Assert.Equal("dictionaries", global.GetProperty("result").GetString());
        Assert.Equal("projects", again.GetProperty("result").GetString());
        Assert.Equal(["projects", "dictionaries"], created);   // router raz na ekran
        Assert.Equal("r4", unknown.GetProperty("id").GetString());
        Assert.Equal(BridgeErrorCodes.BadRequest, unknown.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(BridgeErrorCodes.BadRequest, missing.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(BridgeErrorCodes.BadRequest, bad.GetProperty("error").GetProperty("code").GetString());
        Assert.Null(cancel);

        // Zdarzenie modułu – do okna, z kluczem ekranu.
        dispatcher.Router("projects")!.Publish("Projects.RunFinished", new { code = "PAF" });
        var message = Parse(sent.Single());
        Assert.Equal("projects", message.GetProperty("screen").GetString());
        Assert.Equal("Projects.RunFinished", message.GetProperty("event").GetString());
    }

    [Fact]
    public async Task Failed_screen_setup_is_reported_and_menu_lists_modules()
    {
        var dispatcher = new ScreenDispatcher(screen =>
        {
            if (screen == "import")
                throw new InvalidOperationException("baza niedostępna");
            var router = new BridgeRouter(screen);
            ShellBridgeMethods.Register(router, () => new ShellMenu("TEST", "PZL\\jan", "0.66.0", "Baza: s/d",
                [new ShellModule("dashboard", "Pulpit", null, "dashboard"), new ShellModule("master-data", "Słowniki", "3", "dictionaries")]));
            return router;
        }, _ => { });

        var failed = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r1","screen":"import","method":"Import.GetState","params":null}"""));
        var menu = Parse(await dispatcher.HandleAsync("""{"kind":"request","id":"r2","screen":"shell","method":"Shell.GetMenu","params":null}"""));

        Assert.Equal(BridgeErrorCodes.Internal, failed.GetProperty("error").GetProperty("code").GetString());
        var result = menu.GetProperty("result");
        Assert.Equal("TEST", result.GetProperty("environment").GetString());
        var modules = result.GetProperty("modules");
        Assert.Equal("master-data", modules[1].GetProperty("key").GetString());
        Assert.Equal("dictionaries", modules[1].GetProperty("route").GetString());
        Assert.Equal("3", modules[1].GetProperty("badge").GetString());
    }
}
