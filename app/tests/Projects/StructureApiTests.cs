using System.Text.Json;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Zakładka Struktura ekranu webowego: drzewo z ekranu (ObjectivesApi), rodzaje edycji kolumn (StructureApi).</summary>
public class StructureApiTests
{
    private static PoNode Node(long key, long? parent, int order, string name, bool isVirtual = false) =>
        new() { Key = key, ParentKey = parent, SortOrder = order, Name = name, IsVirtual = isVirtual, WbsElement = isVirtual ? null : $"W-{key}" };

    [Fact]
    public void Tree_from_screen_renumbers_siblings_and_levels()
    {
        var tree = ObjectivesApi.Tree([Node(1, null, 5, "A", true), Node(2, 1, 9, "B"), Node(3, 1, 2, "C"), Node(4, null, 7, "D")]);

        Assert.Equal(["A", "C", "B", "D"], tree.Flatten().Select(x => x.Node.Name));
        Assert.Equal([0, 1], tree.Children(1).Select(n => n.SortOrder));
        Assert.Equal(2, tree.Find(2)!.Level);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("missing-parent")]
    [InlineData("duplicate")]
    public void Tree_from_screen_rejects_broken_trees(string kind)
    {
        PoNode[] nodes = kind switch
        {
            "cycle" => [Node(1, 2, 0, "A"), Node(2, 1, 0, "B")],
            "missing-parent" => [Node(1, 99, 0, "A")],
            _ => [Node(1, null, 0, "A"), Node(1, null, 1, "B")],
        };

        var ex = Assert.Throws<BridgeException>(() => ObjectivesApi.Tree(nodes));
        Assert.Equal(BridgeErrorCodes.InvalidParams, ex.Code);
    }

    [Fact]
    public async Task Objectives_bridge_validates_and_saves_tree_from_screen()
    {
        PoTree? saved = null;
        IReadOnlyList<StructureTask>? savedTasks = null;
        var api = new ObjectivesApi(
            _ => new PoTree([Node(1, null, 0, "A", true), Node(2, 1, 0, "B")]),
            () => "",
            (_, tree, _) => tree.ElementCount == 0 ? [Issue.Error("brak elementów")] : [],
            (_, tree, tasks) =>
            {
                saved = tree;
                savedTasks = tasks;
                return ([], new StoreResult(true, null, 1, 2, 0));
            },
            _ => [new StructureTask { Key = 7, TaskId = 7, Version = 1, ParentKey = 2, Name = "Montaż", Weight = 100, PercentComplete = 100 }]);
        var router = new BridgeRouter(ModuleKeys.Projects);
        api.Register(router);
        async Task<JsonElement> Call(string method, string parameters) =>
            JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement.GetProperty("result");

        var read = await Call("Projects.GetObjectives", """{"code":"M28"}""");
        var issues = await Call("Projects.ValidateObjectives", """{"code":"M28","nodes":[]}""");
        var nodes = """[{"key":1,"nodeId":1,"version":1,"parentKey":null,"sortOrder":0,"level":1,"isVirtual":true,"projectDefinition":null,"wbsElement":null,"name":"A","personResponsible":null,"profitCenter":null,"legacyWbs":null,"performanceObligation":null,"sacObjNumber":null,"isStatistical":false,"isAcctAsstElement":false},{"key":-2,"nodeId":null,"version":null,"parentKey":1,"sortOrder":0,"level":1,"isVirtual":false,"projectDefinition":null,"wbsElement":"W-9","name":"Nowy","personResponsible":null,"profitCenter":null,"legacyWbs":"AC.1","performanceObligation":null,"sacObjNumber":null,"isStatistical":false,"isAcctAsstElement":false}]""";
        var result = await Call("Projects.SaveObjectives", $$"""{"code":"M28","nodes":{{nodes}}}""");
        Assert.Null(savedTasks);   // bez zadań w żądaniu – zadania bez zmian
        var tasks = """[{"key":-1,"taskId":null,"version":null,"parentKey":-2,"parentP1s":null,"sortOrder":0,"name":"Malowanie","weight":100,"percentComplete":25,"baselineStart":"2026-03-01","baselineFinish":null,"actualStart":null,"actualFinish":null}]""";
        await Call("Projects.SaveObjectives", $$"""{"code":"M28","nodes":{{nodes}},"tasks":{{tasks}}}""");

        var task = read.GetProperty("tasks")[0];
        Assert.Equal(("Montaż", "Completed"), (task.GetProperty("name").GetString(), task.GetProperty("status").GetString()));
        Assert.Equal((-2L, 25m, new DateOnly(2026, 3, 1)), (savedTasks![0].ParentKey!.Value, savedTasks[0].PercentComplete, savedTasks[0].BaselineStart!.Value));
        Assert.Equal(2, read.GetProperty("nodes").GetArrayLength());
        Assert.Equal("error", issues[0].GetProperty("level").GetString());
        Assert.True(result.GetProperty("saved").GetBoolean());
        Assert.Equal(2, saved!.Find(-2)!.Level);   // poziom z głębokości
        Assert.Equal("AC.1", saved.Find(-2)!.LegacyWbs);
    }

    [Fact]
    public void Columns_have_editors_only_where_table_allows_editing()
    {
        var editors = StructureApi.Columns.ToDictionary(c => c.Key, c => c.Editor);

        Assert.Equal("check", editors[StructureEdits.Wp]);
        Assert.Equal("cam", editors[StructureEdits.Cam]);
        Assert.Equal("date", editors[StructureEdits.Start]);
        Assert.Equal("number", editors[StructureEdits.Bac]);
        Assert.Equal("text", editors[StructureEdits.Name]);
        Assert.Null(editors[StructureColumns.Acwp]);   // z danych – tylko odczyt
        Assert.Null(editors[StructureColumns.WbsElement]);
        Assert.Equal("number", editors[StructureColumns.TaskWeight]);   // zadania – edycja w wierszach zadań (ekran)
        Assert.Equal("number", editors[StructureColumns.TaskPercent]);
        Assert.Equal(StructureColumns.All.Count, StructureApi.Columns.Count);
    }
    [Fact]
    public void New_psp_elements_from_actuals_go_under_deepest_matching_node_or_beside_element_of_their_project_definition()
    {
        var tree = new PoTree();
        tree.Add(new PoNode { Key = 1, NodeId = 1, WbsElement = "M28-01", Name = "Kabina" });
        tree.Add(new PoNode { Key = 2, NodeId = 2, ParentKey = 1, WbsElement = "M28-01.1", Name = "Podłoga" });
        tree.Add(new PoNode { Key = 3, NodeId = 3, ParentKey = 1, IsVirtual = true, Name = "Grupa" });
        // ZEUS: PSP bez kropek, Project definition 4D075E (z ACTUALS) – element 4D075E000001 pod węzłem wirtualnym.
        tree.Add(new PoNode { Key = 4, NodeId = 4, ParentKey = 3, WbsElement = "4D075E000001", ProjectDefinition = "4D075E000001", Name = "Zeus E" });
        var data = new NewElementsData(
        [
            new("M28-01.1.5", "M28-01", 10m, 0m, "Podłoga – wzmocnienie"), new("M28-01.2", "M28-01", 3m, 0m, "  "), new("M28-01.3", "M28-01", 0m, 4m),
            new("M28-01", "M28-01", 1m, 0m),          // w strukturze – nie jest propozycją
            new("4D075E000002", "4D075E", 5m, 2m),    // obok 4D075E000001 – pod jego rodzicem (Grupa)
            new("X-9", null, 7m, 0m),                 // bez miejsca w strukturze – pomijany
        ], [new("4D075E000001", "4D075E")]);

        var candidates = StructureApi.Candidates(tree, data);

        Assert.Equal(["4D075E000002", "M28-01.1.5", "M28-01.2", "M28-01.3"], candidates.Select(c => c.WbsElement));
        Assert.Equal((3L, "Grupa", 5m, 2m), (candidates[0].ParentKey, candidates[0].ParentName, candidates[0].Acwp, candidates[0].Hours));
        Assert.Equal((2L, "Podłoga", 10m), (candidates[1].ParentKey, candidates[1].ParentName, candidates[1].Acwp));
        Assert.Equal((1L, 4m), (candidates[3].ParentKey, candidates[3].Hours));
        // Nazwa – CO object name z ACTUALS; pusta – brak (web: nazwa = kod elementu).
        Assert.Equal(["Podłoga – wzmocnienie", null], candidates.Skip(1).Take(2).Select(c => c.Name));
    }
}
