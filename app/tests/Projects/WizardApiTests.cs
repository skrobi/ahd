using System.Text.Json;
using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Kreator programu na ekranie webowym (WizardApi): kontrole kroków, pliki przez okna dialogowe, utworzenie programu.</summary>
public sealed class WizardApiTests : IDisposable
{
    private readonly TestServices _services = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pzlev-" + Guid.NewGuid().ToString("N"));

    public WizardApiTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    private static string Error(JsonElement response) => response.GetProperty("error").GetProperty("code").GetString()!;

    /// <summary>Mostek kreatora; open – kolejne ścieżki zwracane przez okno otwierania (null – anulowano).</summary>
    private BridgeRouter Router(ProjectService service, Queue<string?> open, List<string>? saved = null)
    {
        var router = new BridgeRouter(ModuleKeys.Projects);
        new WizardApi(service, (_, file) =>
        {
            var path = Path.Combine(_root, file);
            saved?.Add(path);
            return path;
        }, _ => open.Count > 0 ? open.Dequeue() : null).Register(router);
        return router;
    }

    /// <summary>Serwis bez bazy – kroki, które nie czytają magazynu (kontrole, pliki, foldery).</summary>
    private ProjectService Offline() => new(null!, null!, null!, new ProjectFolders(Path.Combine(_root, "Projekty")), null);

    [Fact]
    public async Task Steps_without_database_check_basics_folders_and_files()
    {
        var router = Router(Offline(), new Queue<string?>([null, TestServices.TestData("Projekty", "PO_M28.xlsx")]));

        var basics = (await Call(router, "Wizard.CheckBasics", """{"code":" m28 ","name":"","type":""}""")).GetProperty("result");
        var noCode = (await Call(router, "Wizard.Folders", """{"code":""}""")).GetProperty("result");
        var cancelled = (await Call(router, "Wizard.ImportObjectives", """{"code":"M28","nodes":[]}""")).GetProperty("result");
        var imported = (await Call(router, "Wizard.ImportObjectives", """{"code":"M28","nodes":[]}""")).GetProperty("result");
        var issues = (await Call(router, "Wizard.ValidateObjectives", $$"""{"code":"M28","nodes":{{imported.GetProperty("nodes").GetRawText()}}}""")).GetProperty("result");
        var unknown = await Call(router, "Wizard.LoadDictionary", """{"dictionary":"Sql","code":"M28","nodes":[]}""");
        var stale = await Call(router, "Wizard.ExportAnalytic", """{"code":"M28"}""");

        Assert.Equal("M28", basics.GetProperty("code").GetString());   // zapis kanoniczny
        Assert.Contains(basics.GetProperty("issues").EnumerateArray(), i => i.GetProperty("level").GetString() == "error");
        Assert.Contains("M28", basics.GetProperty("folderPreview").GetString());
        Assert.Equal("Podaj kod programu w kroku 1", Assert.Single(noCode.GetProperty("checks").EnumerateArray()).GetProperty("message").GetString());
        Assert.Contains("<KOD>", noCode.GetProperty("itRequest").GetString());
        Assert.False(cancelled.GetProperty("done").GetBoolean());
        Assert.True(imported.GetProperty("done").GetBoolean());
        Assert.True(imported.GetProperty("nodes").GetArrayLength() > 0);
        Assert.Equal(JsonValueKind.Array, issues.ValueKind);   // kontrola nakładki z ekranu (ObjectivesValidator)
        Assert.Equal(BridgeErrorCodes.InvalidParams, Error(unknown));
        Assert.Equal("Stale", Error(stale));   // baza analityczna dopiero po podsumowaniu
    }

    [SqlFact]
    public async Task Wizard_loads_dictionaries_summarizes_and_creates_program()
    {
        using var database = new TestDatabase();
        var store = new SqlProjectStore(database.Sql, _services.Clock, _services.User);
        var dictionaries = new SqlDictionaryStore(database.Sql, _services.Clock, _services.User, [.. GlobalDictionaries.Tables, .. ProjectDictionaries.Tables]);
        var service = new ProjectService(store, dictionaries, new SqlJournal(database.Sql, _services.Clock, _services.User), new ProjectFolders(Path.Combine(_root, "Projekty")), null);
        var saved = new List<string>();
        var router = Router(service, new Queue<string?>([TestServices.TestData("Projekty", "PO_M28.xlsx"), TestServices.TestData("Projekty", "Slowniki_M28.xlsx")]), saved);

        var start = (await Call(router, "Wizard.Start")).GetProperty("result");
        var nodes = (await Call(router, "Wizard.ImportObjectives", """{"code":"M28","nodes":[]}""")).GetProperty("result").GetProperty("nodes").GetRawText();
        var tree = $$"""{"code":"M28","nodes":{{nodes}}}""";
        var loaded = (await Call(router, "Wizard.LoadWorkbook", tree)).GetProperty("result");
        var summary = (await Call(router, "Wizard.Summary", $$"""{"code":"M28","name":"M28 – modernizacja","type":"{{ProjectTypes.Internal}}","currencySet":"","nodes":{{nodes}}}""")).GetProperty("result");
        var analytic = (await Call(router, "Wizard.ExportAnalytic", """{"code":"M28"}""")).GetProperty("result");
        var created = (await Call(router, "Wizard.Create",
            $$"""{"code":"M28","name":"M28 – modernizacja","type":"{{ProjectTypes.Internal}}","currencySet":"","runTemplate":null,"nodes":{{nodes}}}""")).GetProperty("result");
        var again = (await Call(router, "Wizard.CheckBasics", $$"""{"code":"M28","name":"x","type":"{{ProjectTypes.Internal}}"}""")).GetProperty("result");

        Assert.Equal(JsonValueKind.Null, start.GetProperty("problem").ValueKind);
        Assert.Contains(start.GetProperty("types").EnumerateArray(), t => t.GetProperty("value").GetString() == ProjectTypes.Internal);
        Assert.StartsWith("Wczytano arkusze", loaded.GetProperty("message").GetString());
        Assert.Contains(loaded.GetProperty("dictionaries").EnumerateArray(), d => d.GetProperty("file").GetString()!.Contains("Slowniki_M28.xlsx"));
        Assert.True(summary.GetProperty("rows").GetArrayLength() > 0);
        Assert.True(analytic.GetProperty("done").GetBoolean());
        Assert.True(File.Exists(Assert.Single(saved)));
        Assert.True(created.GetProperty("created").GetBoolean(), created.GetRawText());
        Assert.NotNull(store.Find("M28"));
        Assert.Contains(again.GetProperty("issues").EnumerateArray(), i => i.GetProperty("level").GetString() == "error");   // kod zajęty
    }
}
