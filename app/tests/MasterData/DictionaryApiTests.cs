using System.Text.Json;
using PzlEv.Modules.MasterData.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Hr;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.MasterData;

/// <summary>
/// Mostek tabeli słownika ekranów webowych (DictionaryApi): tabela z problemami komórek, wpis do komórek (lista powiązana),
/// zapis z numerami wierszy problemów, historia tylko wierszy słownika, Excel z podglądem pod tokenem, otwarcie z filtrem.
/// Zakres słowników – atrapa (bez bazy); zakres globalny – parametry.
/// </summary>
public class DictionaryApiTests
{
    private static readonly DictionarySpec Spec = new()
    {
        Code = "test",
        Name = "Test",
        Description = "Słownik testowy",
        Columns =
        [
            new("Kod", ColumnType.Text, Key: true),
            new("Stawka", ColumnType.Decimal, Required: true),
            new("CAM", ColumnType.Text, Lookup: GlobalDictionaries.Persons),
        ],
    };

    /// <summary>Lista zależna: „Wartość” według „Parametr” (pozycje pod kluczem DictColumn.DependentKey).</summary>
    private static readonly DictionarySpec Dependent = new()
    {
        Code = "dep",
        Name = "Parametry",
        Description = "Lista zależna",
        Columns = [new("Parametr", ColumnType.Text, Key: true), new("Wartość", ColumnType.Text, Lookup: "settings", LookupBy: "Parametr")],
    };

    private static DictRow Row(long? id, string code, string? rate, string? cam = null) =>
        new(id, id is null ? null : 1, new Dictionary<string, string?> { ["Kod"] = code, ["Stawka"] = rate, ["CAM"] = cam });

    private sealed class FakeScope : IDictionaryScope
    {
        public List<DictRow> Rows { get; } = [Row(10, "A", "12.5", "e123"), Row(11, "B", null, "x999")];
        public (IReadOnlyList<DictRow> Working, IReadOnlyList<DictRow> Removed, bool Confirm)? Saved { get; private set; }
        public SaveOutcome Outcome { get; set; } = new(SaveStatus.Saved, [], "Zapisano.");
        public ImportPreview? Applied { get; private set; }

        public IReadOnlyList<DictionaryListItem> List(string? project) => [new(Spec.Code, Spec.Name, Spec.Description, Rows.Count, null, "global", [])];

        public DictionaryTableData Load(string dictionary, string? project) => dictionary == Dependent.Code
            ? new DictionaryTableData(Dependent, [], new Dictionary<string, IReadOnlyList<LookupOption>>
            {
                ["settings"] = [new("1", "1"), new("2", "2")], [DictColumn.DependentKey("settings", "A")] = [new("1", "1")], ["other"] = [new("x", "x")],
            })
            : dictionary == Spec.Code
            ? new DictionaryTableData(Spec, Rows.Select(r => (r, false)).ToList(),
                new Dictionary<string, IReadOnlyList<LookupOption>> { [GlobalDictionaries.Persons] = [new("e123", "Anna Nowak"), new("e456", "Jan Kowalski")] })
            : throw new BridgeException(BridgeErrorCodes.InvalidParams, "Nieznany słownik");

        public SaveOutcome Save(string dictionary, string? project, IReadOnlyList<DictRow> working, IReadOnlyList<DictRow> removed, bool confirmWarnings)
        {
            Saved = (working, removed, confirmWarnings);
            return Outcome;
        }

        public string OpenTitle(string dictionary, string? project) => "Wczytaj";

        public ImportPreview ReadFile(string dictionary, string? project, string path) =>
            new(dictionary, "plik.xlsx", ["C"], ["A – Stawka: 12,5 → 13"], [], [Issue.Warning("uwaga", "wiersz 2 w pliku")], [Row(null, "C", "1")], []);

        public SaveOutcome ApplyFile(string dictionary, string? project, ImportPreview preview)
        {
            Applied = preview;
            return new SaveOutcome(SaveStatus.Saved, [], "Zapisano z pliku.");
        }

        public (string Title, string FileName) ExportTarget(string dictionary, string? project) => ("Pobierz", "test.xlsx");

        public string Export(string dictionary, string? project, string path) => $"Zapisano {path}";

        public IReadOnlyList<DictionaryEntryRow> History(long rowId) =>
        [
            new(1, rowId, 1, Spec.Code, null, "A", new Dictionary<string, string?> { ["Kod"] = "A", ["Stawka"] = "10", ["CAM"] = "e456" },
                new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero), "jan", new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero), "anna"),
            new(2, rowId, 2, Spec.Code, null, "A", new Dictionary<string, string?> { ["Kod"] = "A", ["Stawka"] = "12.5", ["CAM"] = "e123" },
                new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero), "anna", null, null),
        ];
    }

    private static (BridgeRouter Router, FakeScope Scope, DictionaryApi Api) Create(string? openPath = "C:\\plik.xlsx")
    {
        var scope = new FakeScope();
        var api = new DictionaryApi(scope, new DictionaryUi((_, file) => $"C:\\{file}", _ => openPath));
        var router = new BridgeRouter(ModuleKeys.MasterData);
        api.Register(router);
        return (router, scope, api);
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters)
    {
        var response = JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;
        Assert.True(response.GetProperty("ok").GetBoolean(), response.ToString());
        return response.GetProperty("result");
    }

    private static async Task<string> Error(BridgeRouter router, string method, string parameters)
    {
        var response = JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;
        Assert.False(response.GetProperty("ok").GetBoolean());
        return response.GetProperty("error").GetProperty("code").GetString()!;
    }

    [Fact]
    public async Task Table_has_display_cells_cell_problems_and_used_lookups()
    {
        var (router, _, _) = Create();

        var table = await Call(router, "Dictionaries.Get", """{"dictionary":"test"}""");

        var rows = table.GetProperty("rows");
        Assert.Equal("12,5", rows[0].GetProperty("cells")[1].GetString());   // ValueFormat.Display – jak tabela WPF
        Assert.Equal(0, rows[0].GetProperty("problems").GetArrayLength());
        var problems = rows[1].GetProperty("problems");
        Assert.Contains(problems.EnumerateArray(), p => p.GetProperty("column").GetInt32() == 1 && p.GetProperty("level").GetString() == "error");
        Assert.Contains(problems.EnumerateArray(), p => p.GetProperty("column").GetInt32() == 2 && p.GetProperty("level").GetString() == "warning");
        Assert.Equal("decimal", table.GetProperty("columns")[1].GetProperty("type").GetString());
        Assert.True(table.GetProperty("columns")[0].GetProperty("required").GetBoolean());   // klucz – wymagany
        Assert.Equal(2, table.GetProperty("lookups").GetProperty(GlobalDictionaries.Persons).GetArrayLength());
    }

    [Fact]
    public async Task Dependent_lookup_column_carries_its_parent_column_and_lists_per_parent_value()
    {
        var (router, _, _) = Create();

        var table = await Call(router, "Dictionaries.Get", """{"dictionary":"dep"}""");

        Assert.Equal("Parametr", table.GetProperty("columns")[1].GetProperty("lookupBy").GetString());
        Assert.Equal(JsonValueKind.Null, table.GetProperty("columns")[0].GetProperty("lookupBy").ValueKind);
        var lookups = table.GetProperty("lookups");
        Assert.Equal(1, lookups.GetProperty("settings|A").GetArrayLength());
        Assert.Equal(2, lookups.GetProperty("settings").GetArrayLength());
        Assert.False(lookups.TryGetProperty("other", out _));   // słownik spoza kolumn tabeli
    }

    [Fact]
    public async Task Typed_cells_resolve_lookup_labels_and_report_problems()
    {
        var (router, _, _) = Create();

        var cells = await Call(router, "Dictionaries.CheckCells",
            """{"dictionary":"test","cells":[{"column":2,"text":"anna nowak"},{"column":1,"text":"abc"},{"column":1,"text":" 1 250,5 "},{"column":2,"text":"Ktoś"}]}""");

        Assert.Equal("e123", cells[0].GetProperty("value").GetString());
        Assert.Equal(JsonValueKind.Null, cells[0].GetProperty("level").ValueKind);
        Assert.Equal("error", cells[1].GetProperty("level").GetString());
        Assert.Equal("1 250,5", cells[2].GetProperty("value").GetString());
        Assert.Equal(JsonValueKind.Null, cells[2].GetProperty("level").ValueKind);
        Assert.Equal("warning", cells[3].GetProperty("level").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, await Error(router, "Dictionaries.CheckCells", """{"dictionary":"test","cells":[{"column":7,"text":"x"}]}"""));
    }

    [Fact]
    public async Task Save_sends_rows_by_column_and_maps_row_issues_to_request_rows()
    {
        var (router, scope, _) = Create();
        scope.Outcome = new SaveOutcome(SaveStatus.NeedsConfirmation, [Issue.Warning("podobne wartości", "wiersz 2"), Issue.Warning("ogólne")], "Potwierdź.");

        var result = await Call(router, "Dictionaries.Save",
            """{"dictionary":"test","rows":[{"rowId":10,"version":1,"cells":["A","13",null]},{"rowId":null,"version":null,"cells":["C","1","e123"]}],"removed":[{"rowId":11,"version":1,"cells":["B",null,"x999"]}],"confirmWarnings":false}""");

        Assert.Equal("needsConfirmation", result.GetProperty("status").GetString());
        Assert.Equal(1, result.GetProperty("issues")[0].GetProperty("row").GetInt32());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("issues")[1].GetProperty("row").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("table").ValueKind);   // bez zapisu – tabela ekranu zostaje
        var (working, removed, confirm) = scope.Saved!.Value;
        Assert.False(confirm);
        Assert.Equal("13", working[0]["Stawka"]);
        Assert.Null(working[1].RowId);
        Assert.Equal(11, removed[0].RowId);
        Assert.Equal(BridgeErrorCodes.InvalidParams, await Error(router, "Dictionaries.Save",
            """{"dictionary":"test","rows":[{"rowId":null,"version":null,"cells":["C"]}],"removed":[],"confirmWarnings":true}"""));
    }

    [Fact]
    public async Task Saved_dictionary_comes_back_as_fresh_table()
    {
        var (router, _, _) = Create();

        var result = await Call(router, "Dictionaries.Save", """{"dictionary":"test","rows":[],"removed":[],"confirmWarnings":true}""");

        Assert.Equal("saved", result.GetProperty("status").GetString());
        Assert.Equal(2, result.GetProperty("table").GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task History_is_newest_first_with_lookup_labels_and_only_for_rows_of_the_dictionary()
    {
        var (router, _, _) = Create();

        var history = await Call(router, "Dictionaries.History", """{"dictionary":"test","rowId":10}""");

        Assert.Equal("bieżąca", history[0].GetProperty("note").GetString());
        Assert.Contains("CAM: Anna Nowak", history[0].GetProperty("values").GetString());
        Assert.StartsWith("zastąpiona", history[1].GetProperty("note").GetString());
        Assert.Equal("Stale", await Error(router, "Dictionaries.History", """{"dictionary":"test","rowId":999}"""));
    }

    [Fact]
    public async Task File_preview_waits_under_token_and_is_applied_once()
    {
        var (router, scope, _) = Create();

        var preview = await Call(router, "Dictionaries.ReadFile", """{"dictionary":"test"}""");
        var token = preview.GetProperty("token").GetString()!;
        var applied = await Call(router, "Dictionaries.ApplyFile", $$"""{"token":"{{token}}"}""");

        Assert.True(preview.GetProperty("read").GetBoolean());
        Assert.Equal(["+ C", "~ A – Stawka: 12,5 → 13"], preview.GetProperty("lines").EnumerateArray().Select(l => l.GetString()));
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("issues")[0].GetProperty("row").ValueKind);   // wiersz pliku, nie tabeli
        Assert.Equal("saved", applied.GetProperty("status").GetString());
        Assert.Equal("C", scope.Applied!.Working[0]["Kod"]);
        Assert.Equal("Stale", await Error(router, "Dictionaries.ApplyFile", $$"""{"token":"{{token}}"}"""));
    }

    [Fact]
    public async Task Cancelled_file_dialog_reads_nothing()
    {
        var (router, _, _) = Create(openPath: null);

        var preview = await Call(router, "Dictionaries.ReadFile", """{"dictionary":"test"}""");

        Assert.False(preview.GetProperty("read").GetBoolean());
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("token").ValueKind);
    }

    [Fact]
    public void Preview_with_errors_gets_no_token()
    {
        var (_, _, api) = Create();

        var view = api.Preview("test", null, new ImportPreview("test", "plik", ["C"], [], [], [Issue.Error("zły typ", "wiersz 3 w pliku")], [], []), "Plik");

        Assert.Null(view.Token);
        Assert.True(view.HasErrors);
        Assert.Equal("Plik ma błędy (ERROR) – nie można wczytać.", view.Message);
    }

    [Fact]
    public async Task Open_request_is_taken_once()
    {
        var (router, _, api) = Create();
        api.Open("test", "A");

        var first = await Call(router, "Dictionaries.TakeOpen", "null");
        var second = await Call(router, "Dictionaries.TakeOpen", "null");

        Assert.Equal("A", first.GetProperty("filter").GetString());
        Assert.Equal(JsonValueKind.Null, second.ValueKind);
    }

    [Fact]
    public void Global_scope_accepts_only_listed_global_dictionaries()
    {
        Assert.Equal(GlobalDictionaries.Persons, GlobalDictionaryScope.Spec(GlobalDictionaries.Persons, null).Code);
        Assert.Throws<BridgeException>(() => GlobalDictionaryScope.Spec(GlobalDictionaries.Persons, "M28"));
        Assert.Throws<BridgeException>(() => GlobalDictionaryScope.Spec(GlobalDictionaries.CasBurdenFormulas, null));   // ukryty – okno formuł
        Assert.DoesNotContain(GlobalDictionaryScope.Specs, s => s.Hidden);
    }

    [Fact]
    public void Hr_candidate_details_like_the_wpf_picker()
    {
        var person = new HrPerson("e123", "00012345", "Anna", "Nowak", "anna.nowak@example.com", "W30", "IT", "Informatyka", "Analityk", "P", "N");

        var candidate = MasterDataApi.Candidate(person, "już w słowniku");

        Assert.Equal("Anna Nowak", candidate.Name);
        Assert.Equal("00012345 · e123 · anna.nowak@example.com · IT", candidate.Details);
        Assert.Equal("już w słowniku", candidate.Blocked);
    }
}
