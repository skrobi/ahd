using System.Text.Json;
using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Administration.Models;
using PzlEv.Modules.Administration.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Files;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Administration;

/// <summary>Ekran webowy Administracja: metody Admin.* (jak ekran WPF) – kolumny z pliku, pola parsera, zapis i usuwanie w bazie.</summary>
public sealed class AdministrationApiTests : IDisposable
{
    private readonly TestServices _services = new();
    private TestDatabase? _database;

    public void Dispose() => _database?.Dispose();

    private BridgeRouter Router(Func<string, string?>? openFile = null)
    {
        _database = new TestDatabase();
        var service = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User),
            new SqlJournal(_database.Sql, _services.Clock, _services.User));
        var router = new BridgeRouter(ModuleKeys.Administration);
        new AdministrationApi(service, openFile).Register(router);
        return router;
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    [Fact]
    public void Columns_from_file_add_new_fields_with_samples_and_mark_missing_columns()
    {
        ParserField[] fields = [new("WbsElement", "WBS Element", FieldTypes.Text, 100), new("Old", "Old Column", FieldTypes.Text), new("Note", "", FieldTypes.Text)];
        var data = new TabularData(["WBS Element", "Amount"], [[null, ""], ["A-1", " 12,5 "]], "xlsx", "Dane", null, null);

        var columns = SourceConfigService.ColumnsFromFile(fields, data, "ACT.xlsx");

        Assert.Equal(["WbsElement", "Old", "Note", "Amount"], columns.Fields.Select(f => f.Field));
        Assert.Equal(["A-1", "— brak kolumny w pliku —", "", "12,5"], columns.Samples);
        Assert.Equal(1, columns.Added);
        Assert.Equal("Plik ACT.xlsx (arkusz Dane): 2 kolumn. Nowe pola (1): Amount – sprawdź typy. " +
                     "Kolumn parsera nie ma w pliku: Old Column – wyczyść „Kolumna w pliku” albo usuń pole. Zapisz parser.", columns.Message);
    }

    /// <summary>Ekran programu (Konfiguracja → „Nowe źródło…”): tylko okno definicji źródła – Admin.Get i Admin.SaveDefinition, bez reszty Administracji.</summary>
    [SqlFact]
    public async Task Definition_editor_on_another_screen_exposes_only_get_and_save_definition()
    {
        _database = new TestDatabase();
        var service = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User),
            new SqlJournal(_database.Sql, _services.Clock, _services.User));
        var router = new BridgeRouter(ModuleKeys.Projects);

        new AdministrationApi(service).RegisterDefinitionEditor(router);

        Assert.True((await Call(router, "Admin.Get")).GetProperty("ok").GetBoolean());
        Assert.False((await Call(router, "Admin.DeleteDefinition", """{"definitionId":1,"version":1}""")).GetProperty("ok").GetBoolean());
        Assert.False((await Call(router, "Admin.SaveLocation", """{"name":"X","path":"C:\\x"}""")).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Field_from_screen_parses_numbers_and_required_needs_column()
    {
        var field = AdministrationApi.Field(new ParserFieldInput("Amount", " Amount ", FieldTypes.Decimal, "", " 6 ", true, ""));
        Assert.Equal(new ParserField("Amount", " Amount ", FieldTypes.Decimal, null, 6, true, null), field);

        var invalid = AdministrationApi.Field(new ParserFieldInput(null, " ", null, "abc", null, true, "T03"));
        Assert.Equal(new ParserField("", " ", FieldTypes.Text, -1, null, false, "T03"), invalid);
    }

    [Fact]
    public void Columns_from_file_without_dialog_is_unavailable_and_cancel_reads_nothing()
    {
        var service = new SourceConfigService(null!, null!);
        var unavailable = Assert.Throws<BridgeException>(() => new AdministrationApi(service).ColumnsFromFile(new AdminColumnsRequest(null)));
        Assert.Equal("Unavailable", unavailable.Code);

        var cancelled = new AdministrationApi(service, _ => null).ColumnsFromFile(new AdminColumnsRequest([]));
        Assert.False(cancelled.Done);
        Assert.Empty(cancelled.Fields);

        var unreadable = new AdministrationApi(service, _ => Path.Combine(Path.GetTempPath(), $"brak-{Guid.NewGuid():N}.xlsx")).ColumnsFromFile(new AdminColumnsRequest([]));
        Assert.False(unreadable.Done);
        Assert.StartsWith("Nie udało się odczytać pliku brak-", unreadable.Message);
    }

    [SqlFact]
    public async Task Definition_save_history_and_delete_through_bridge()
    {
        var router = Router();
        var view = (await Call(router, "Admin.Get")).GetProperty("result");
        Assert.Equal(FieldTypes.DefaultTextLength, view.GetProperty("defaultTextLength").GetInt32());
        Assert.Equal("tekst", view.GetProperty("fieldTypes")[0].GetProperty("label").GetString());

        var invalid = (await Call(router, "Admin.SaveDefinition", """{"definitionId":null,"version":null,"code":null,"prefix":"","reportType":null,"parser":null,"active":true}""")).GetProperty("result");
        Assert.False(invalid.GetProperty("success").GetBoolean());
        Assert.NotEqual(0, invalid.GetProperty("issues").GetArrayLength());

        var saved = (await Call(router, "Admin.SaveDefinition", """{"definitionId":null,"version":null,"code":"TESTSRC","prefix":"TST_","reportType":"test","parser":"","active":true}""")).GetProperty("result");
        Assert.True(saved.GetProperty("success").GetBoolean(), saved.GetRawText());
        var definition = (await Call(router, "Admin.Get")).GetProperty("result").GetProperty("definitions").EnumerateArray().Single(d => d.GetProperty("code").GetString() == "TESTSRC");
        var id = definition.GetProperty("definitionId").GetInt64();

        var changed = (await Call(router, "Admin.SaveDefinition", $$"""{"definitionId":{{id}},"version":1,"code":"TESTSRC","prefix":"TST2_","reportType":"test","parser":"","active":false}""")).GetProperty("result");
        Assert.True(changed.GetProperty("success").GetBoolean(), changed.GetRawText());
        var history = (await Call(router, "Admin.DefinitionHistory", $$"""{"id":{{id}}}""")).GetProperty("result");
        Assert.Equal([2, 1], history.EnumerateArray().Select(h => h.GetProperty("version").GetInt32()));

        var stale = (await Call(router, "Admin.DeleteDefinition", $$"""{"definitionId":{{id}},"version":1}""")).GetProperty("result");
        Assert.False(stale.GetProperty("success").GetBoolean());
        var deleted = (await Call(router, "Admin.DeleteDefinition", $$"""{"definitionId":{{id}},"version":2}""")).GetProperty("result");
        Assert.True(deleted.GetProperty("success").GetBoolean(), deleted.GetRawText());
        Assert.DoesNotContain((await Call(router, "Admin.Get")).GetProperty("result").GetProperty("definitions").EnumerateArray(),
            d => d.GetProperty("code").GetString() == "TESTSRC");
    }

    [SqlFact]
    public async Task Parser_and_location_saved_through_bridge()
    {
        var router = Router();
        var parser = (await Call(router, "Admin.SaveParser", """
            {"parserId":null,"version":null,"code":"TESTP","name":"Test","active":true,
             "fields":[{"field":"Wbs","column":"WBS","type":"text","length":"100","padDigits":"","required":true,"slot":""},
                       {"field":"Amount","column":"Amount","type":"decimal","length":"","padDigits":"","required":false,"slot":null}]}
            """)).GetProperty("result");
        Assert.True(parser.GetProperty("success").GetBoolean(), parser.GetRawText());
        var row = (await Call(router, "Admin.Get")).GetProperty("result").GetProperty("parsers").EnumerateArray().Single(p => p.GetProperty("code").GetString() == "TESTP");
        Assert.Equal(2, row.GetProperty("fields").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(row.GetProperty("fields")[0].GetProperty("slot").GetString()));
        Assert.Contains("T", row.GetProperty("slotUsage").GetString());
        var history = (await Call(router, "Admin.ParserHistory", $$"""{"id":{{row.GetProperty("parserId").GetInt64()}}}""")).GetProperty("result");
        Assert.Equal(1, history.GetArrayLength());

        var badLength = (await Call(router, "Admin.SaveParser", """
            {"parserId":null,"version":null,"code":"TESTQ","name":"Q","active":true,"fields":[{"field":"A","column":"A","type":"text","length":"x","padDigits":"","required":false,"slot":""}]}
            """)).GetProperty("result");
        Assert.False(badLength.GetProperty("success").GetBoolean());

        var location = (await Call(router, "Admin.SaveLocation", """{"locationId":null,"version":null,"name":"Test","path":"https://firma.sharepoint.com/sites/ev/Shared%20Documents/RABIT","active":true}""")).GetProperty("result");
        Assert.True(location.GetProperty("success").GetBoolean(), location.GetRawText());
        var saved = (await Call(router, "Admin.Get")).GetProperty("result").GetProperty("locations").EnumerateArray().Single(l => l.GetProperty("name").GetString() == "Test");
        Assert.StartsWith(@"\\firma.sharepoint.com@SSL\DavWWWRoot\", saved.GetProperty("path").GetString());

        var locationDeleted = (await Call(router, "Admin.DeleteLocation", $$"""{"id":{{saved.GetProperty("locationId").GetInt64()}},"version":{{saved.GetProperty("version").GetInt32()}}}""")).GetProperty("result");
        Assert.True(locationDeleted.GetProperty("success").GetBoolean(), locationDeleted.GetRawText());
        var parserDeleted = (await Call(router, "Admin.DeleteParser", $$"""{"id":{{row.GetProperty("parserId").GetInt64()}},"version":{{row.GetProperty("version").GetInt32()}}}""")).GetProperty("result");
        Assert.True(parserDeleted.GetProperty("success").GetBoolean(), parserDeleted.GetRawText());
        var after = (await Call(router, "Admin.Get")).GetProperty("result");
        Assert.DoesNotContain(after.GetProperty("parsers").EnumerateArray(), p => p.GetProperty("code").GetString() == "TESTP");
        Assert.DoesNotContain(after.GetProperty("locations").EnumerateArray(), l => l.GetProperty("name").GetString() == "Test");
    }
}
