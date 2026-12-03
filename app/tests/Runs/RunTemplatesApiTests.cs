using System.Text.Json;
using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Models;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Runs;

/// <summary>Ekran webowy Przebiegi: etap z kafelka, kontrola reguły i metody RunTemplates.* / RunRules.* na bazie (jak ekran WPF).</summary>
public sealed class RunTemplatesApiTests : IDisposable
{
    private readonly TestServices _services = new();
    private TestDatabase? _database;

    public void Dispose() => _database?.Dispose();

    private BridgeRouter Router()
    {
        _database = new TestDatabase();
        var dictionaries = new DictionaryService(new SqlDictionaryStore(_database.Sql, _services.Clock, _services.User, GlobalDictionaries.Tables),
            new SqlJournal(_database.Sql, _services.Clock, _services.User));
        var store = new SqlRunStore(_database.Sql);
        var router = new BridgeRouter(ModuleKeys.Runs);
        new RunTemplatesApi(new RunTemplateService(dictionaries, store), store).Register(router);
        return router;
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement.GetProperty("result");

    [Fact]
    public void Step_from_tile_normalizes_gate_approval_rules_and_condition()
    {
        var checks = RunTemplatesApi.Step(new RunStepInput(" Walidacja ", RunActions.Checks, RunGates.Info, false, " ", RunConditions.Closing, true, ["A", "B"]), 3);
        Assert.Equal(new RunStepDefinition(3, "Walidacja", RunActions.Checks, RunGates.Info, false, [], null, RunConditions.Always, false) with { Elements = checks.Elements }, checks);
        Assert.Equal(["A", "B"], checks.Elements.Select(e => e.Element));

        var etc = RunTemplatesApi.Step(new RunStepInput("ETC", RunActions.ApproveEtc, RunGates.Confirm, false, null, RunConditions.Always, true, ["A"]), 4);
        Assert.Equal((RunGates.Info, true, 0, RunConditions.Always, true), (etc.WarningGate, etc.Approval, etc.Elements.Count, etc.Condition, etc.Notify));

        var start = RunTemplatesApi.Step(new RunStepInput("Start", RunActions.StartEtc, RunGates.Info, true, null, RunConditions.Always, false, ["A"]), 4);
        Assert.Equal((RunGates.Confirm, false, 0, RunConditions.Always, true), (start.WarningGate, start.Approval, start.Elements.Count, start.Condition, start.Notify));

        var close = RunTemplatesApi.Step(new RunStepInput("Z", RunActions.ClosePeriod, null, false, null, null, true, null), 5);
        Assert.Equal((true, RunConditions.Closing, false), (close.Approval, close.Condition, close.Notify));
        Assert.Equal(RunGates.Confirm, RunTemplatesApi.Step(new RunStepInput("Ł", RunActions.Reconcile, RunGates.Info, false, null, null, false, null), 6).WarningGate);
    }

    [Fact]
    public void Rule_check_reports_name_and_query_errors_and_tables()
    {
        Assert.Equal("Nazwa reguły pusta", RunTemplatesApi.Check(new RunRuleInput(" ", "ERROR", true, "SELECT 1", null, null)).Error);
        var ok = RunTemplatesApi.Check(new RunRuleInput("R", "ERROR", true, RunTemplatesApi.NewRuleSql, null, null));
        Assert.Equal("", ok.Error);
        Assert.Contains("biezace", ok.Tables);
        Assert.NotEqual("", RunTemplatesApi.Check(new RunRuleInput("R", "ERROR", true, "DELETE FROM biezace", null, null)).Error);
    }

    [SqlFact]
    public async Task Templates_created_saved_copied_and_deleted_through_bridge()
    {
        var router = Router();
        var view = await Call(router, "RunTemplates.Get");
        Assert.True(view.GetProperty("missingStarters").GetBoolean());
        Assert.Equal(7, view.GetProperty("palette").GetArrayLength());   // RunActions.All (z Weryfikacją programu)
        Assert.True(view.GetProperty("rulesAreStarters").GetBoolean());

        Assert.True((await Call(router, "RunTemplates.CreateStarters")).GetProperty("success").GetBoolean());
        view = await Call(router, "RunTemplates.Get");
        Assert.False(view.GetProperty("missingStarters").GetBoolean());
        var cas = view.GetProperty("templates").EnumerateArray().Single(t => t.GetProperty("code").GetString() == RunDefinitions.CasCode);
        // Jak ekran (TemplateEditor.stepInput): etap do zapisu bez „fixed” – klocek stały rozpoznaje serwer.
        var stepsArray = System.Text.Json.Nodes.JsonNode.Parse(cas.GetProperty("steps").GetRawText())!.AsArray();
        foreach (var step in stepsArray)
            step!.AsObject().Remove("fixed");
        var steps = stepsArray.ToJsonString();

        var duplicate = await Call(router, "RunTemplates.Save", $$$"""{"isNew":true,"template":{"code":"cas","projectType":"CAS","isActive":false,"description":"","steps":{{{steps}}}}}""");
        Assert.False(duplicate.GetProperty("success").GetBoolean());

        var copy = await Call(router, "RunTemplates.Save", $$$"""{"isNew":true,"template":{"code":"CAS – kopia","projectType":"CAS","isActive":false,"description":"Kopia","steps":{{{steps}}}}}""");
        Assert.True(copy.GetProperty("success").GetBoolean(), copy.GetRawText());
        view = await Call(router, "RunTemplates.Get");
        var saved = view.GetProperty("templates").EnumerateArray().Single(t => t.GetProperty("code").GetString() == "CAS – kopia");
        Assert.False(saved.GetProperty("isActive").GetBoolean());
        Assert.Equal(cas.GetProperty("steps").GetArrayLength(), saved.GetProperty("steps").GetArrayLength());
        Assert.True(saved.GetProperty("steps")[0].GetProperty("fixed").GetBoolean());

        var noImport = await Call(router, "RunTemplates.Save", """{"isNew":false,"template":{"code":"CAS – kopia","projectType":"CAS","isActive":false,"description":"","steps":[]}}""");
        Assert.False(noImport.GetProperty("success").GetBoolean());
        Assert.NotEqual(0, noImport.GetProperty("issues").GetArrayLength());

        Assert.True((await Call(router, "RunTemplates.Delete", """{"code":"CAS – kopia"}""")).GetProperty("success").GetBoolean());
        Assert.DoesNotContain((await Call(router, "RunTemplates.Get")).GetProperty("templates").EnumerateArray(), t => t.GetProperty("code").GetString() == "CAS – kopia");
    }

    [SqlFact]
    public async Task Rules_saved_renamed_refused_when_used_and_deleted_through_bridge()
    {
        var router = Router();
        var rule = $$"""{"name":"Test API","level":"ERROR","isActive":true,"sql":{{JsonSerializer.Serialize(RunTemplatesApi.NewRuleSql)}},"resultTemplate":"{ElementWBS}","description":""}""";
        var saved = await Call(router, "RunRules.Save", $$"""{"original":null,"rule":{{rule}}}""");
        Assert.True(saved.GetProperty("success").GetBoolean(), saved.GetRawText());
        var view = await Call(router, "RunTemplates.Get");
        Assert.False(view.GetProperty("rulesAreStarters").GetBoolean());
        var count = view.GetProperty("rules").GetArrayLength();
        Assert.Contains(view.GetProperty("rules").EnumerateArray(), r => r.GetProperty("name").GetString() == "Test API" && r.GetProperty("level").GetString() == "ERROR");

        var duplicate = await Call(router, "RunRules.Save", $$"""{"original":null,"rule":{{rule}}}""");
        Assert.False(duplicate.GetProperty("success").GetBoolean());
        var invalid = await Call(router, "RunRules.Save", """{"original":null,"rule":{"name":"Zła","level":"ERROR","isActive":true,"sql":"DELETE FROM biezace","resultTemplate":null,"description":null}}""");
        Assert.StartsWith("Reguła nie zapisana", invalid.GetProperty("message").GetString());

        var renamed = await Call(router, "RunRules.Save", $$"""{"original":"Test API","rule":{{rule.Replace("Test API", "Test API 2")}}}""");
        Assert.True(renamed.GetProperty("success").GetBoolean(), renamed.GetRawText());
        view = await Call(router, "RunTemplates.Get");
        Assert.Equal(count, view.GetProperty("rules").GetArrayLength());

        var used = view.GetProperty("templates").GetArrayLength() == 0;
        Assert.True(used);   // bez szablonów – reguła nieużywana
        Assert.True((await Call(router, "RunRules.Delete", """{"name":"test api 2"}""")).GetProperty("success").GetBoolean());
        Assert.Equal(count - 1, (await Call(router, "RunTemplates.Get")).GetProperty("rules").GetArrayLength());

        await Call(router, "RunTemplates.CreateStarters");
        var starterRule = RunRules.EvStarters[^1].Name;
        var refused = await Call(router, "RunRules.Delete", $$"""{"name":{{JsonSerializer.Serialize(starterRule)}}}""");
        Assert.False(refused.GetProperty("success").GetBoolean());
        Assert.Contains("zaznaczona w szablonach", refused.GetProperty("message").GetString());

        var test = await Call(router, "RunRules.Test", $$"""{"project":"BRAK","rule":{{rule}}}""");
        Assert.Contains("nie ma uruchomienia", test.GetProperty("error").GetString());
    }
}
