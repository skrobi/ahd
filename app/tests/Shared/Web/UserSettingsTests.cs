using System.Text.Json;
using PzlEv.Shared.Utils.Config;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Shared.Web;

/// <summary>Ustawienia widoku użytkownika: plik per konto, zakres ekranu, ograniczenia App.SaveSetting.</summary>
public class UserSettingsTests
{
    private static string TempFile() => Path.Combine(Directory.CreateTempSubdirectory().FullName, "ustawienia.json");

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Values_are_kept_per_account_and_screen()
    {
        var path = TempFile();
        var anna = new FileUserSettings(path, @"PZL\anowak");
        anna.Write("dashboard", "panels.events", Json("true"));
        anna.Write("dashboard", "panels.cards", Json("""{"mode":"compact"}"""));
        anna.Write("import", "panels.events", Json("false"));
        new FileUserSettings(path, @"PZL\jkowalski").Write("dashboard", "panels.events", Json("false"));

        var read = new FileUserSettings(path, @"PZL\anowak").Read("dashboard");

        Assert.True(read["panels.events"].GetBoolean());
        Assert.Equal("compact", read["panels.cards"].GetProperty("mode").GetString());
        Assert.False(new FileUserSettings(path, @"PZL\jkowalski").Read("dashboard")["panels.events"].GetBoolean());
        Assert.Empty(new FileUserSettings(path, @"PZL\inny").Read("dashboard"));
    }

    [Fact]
    public void Missing_or_damaged_file_gives_defaults()
    {
        var path = TempFile();
        Assert.Empty(new FileUserSettings(path, "u").Read("dashboard"));

        File.WriteAllText(path, "{ uszkodzony");
        Assert.Empty(new FileUserSettings(path, "u").Read("dashboard"));

        new FileUserSettings(path, "u").Write("dashboard", "a", Json("1"));   // uszkodzony plik zastąpiony
        Assert.Equal(1, new FileUserSettings(path, "u").Read("dashboard")["a"].GetInt32());
    }

    [Fact]
    public async Task Bridge_methods_read_and_write_only_own_screen()
    {
        var settings = new FileUserSettings(TempFile(), "u");
        settings.Write("import", "secret", Json("1"));
        var router = new BridgeRouter("dashboard");
        var services = new TestServices().App(Path.GetTempPath(), new SqlDatabase(new SqlSettings("s", "d", "FINOP", "PZLEV_"), "test"));
        CommonBridgeMethods.Register(router, services, "1", _ => { }, settings);

        async Task<JsonElement> Call(string method, string parameters) =>
            JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

        var saved = await Call("App.SaveSetting", """{"key":"panels.events","value":true}""");
        var read = await Call("App.GetSettings", "null");
        var badKey = await Call("App.SaveSetting", """{"key":"../x","value":1}""");
        var tooBig = await Call("App.SaveSetting", $$"""{"key":"big","value":"{{new string('x', CommonBridgeMethods.MaxSettingLength)}}"}""");
        var noValue = await Call("App.SaveSetting", """{"key":"a"}""");

        Assert.True(saved.GetProperty("ok").GetBoolean());
        var result = read.GetProperty("result");
        Assert.True(result.GetProperty("panels.events").GetBoolean());
        Assert.False(result.TryGetProperty("secret", out _));   // ustawienie innego ekranu niewidoczne
        Assert.Equal(BridgeErrorCodes.InvalidParams, badKey.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, tooBig.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, noValue.GetProperty("error").GetProperty("code").GetString());
    }
}
