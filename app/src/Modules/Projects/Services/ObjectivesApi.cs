using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka edytora Performance Objectives na ekranie webowym programu (zakładka Struktura): drzewo edytowane
/// w całości na ekranie (przenoszenie, kolejność, grupowanie, węzły wirtualne, cofanie), C# – odczyt, kontrola
/// (ObjectivesValidator przez ProjectService.ValidateObjectives) i zapis z historią (ProjectService.SaveObjectives – te same co
/// edytor WPF). Ekran wysyła całe drzewo; kolejność rodzeństwa i poziomy przeliczane w C# (PoTree), przed kontrolą i zapisem.
/// Zadania (Tasks) pod węzłami – w tej samej wersji roboczej i tym samym zapisie (tasks null – bez zmian zadań).
/// </summary>
public sealed class ObjectivesApi(
    Func<string, PoTree> read,
    Func<string> mappingInfo,
    Func<string, PoTree, IReadOnlyList<StructureTask>?, List<Issue>> validate,
    Func<string, PoTree, IReadOnlyList<StructureTask>?, (List<Issue> Issues, StoreResult? Result)> save,
    Func<string, IReadOnlyList<StructureTask>> tasks)
{
    /// <summary>Największa liczba węzłów nakładki przyjmowana z ekranu (nakładki PZL – do kilku tysięcy elementów).</summary>
    public const int MaxNodes = 50_000;

    public void Register(BridgeRouter router)
    {
        router.Register<ProjectCodeRequest, ObjectivesView>("Projects.GetObjectives", (request, _) =>
            Task.FromResult(new ObjectivesView(read(Code(request.Code)).Flatten().Select(x => x.Node).ToList(), mappingInfo(), tasks(Code(request.Code)))));
        router.Register<ObjectivesRequest, IReadOnlyList<ObjectivesIssue>>("Projects.ValidateObjectives", (request, _) =>
            Task.FromResult<IReadOnlyList<ObjectivesIssue>>(validate(Code(request.Code), Tree(request.Nodes), Tasks(request.Tasks)).Select(View).ToList()));
        router.Register<ObjectivesRequest, ObjectivesSaveResult>("Projects.SaveObjectives", (request, _) =>
        {
            var (issues, result) = save(Code(request.Code), Tree(request.Nodes), Tasks(request.Tasks));
            return Task.FromResult(new ObjectivesSaveResult(result?.Success == true, issues.Select(View).ToList(), result?.Conflict,
                result?.Added ?? 0, result?.Updated ?? 0, result?.Removed ?? 0));
        });
    }

    /// <summary>
    /// Drzewo z węzłów ekranu: klucze unikalne, rodzic istnieje, bez cykli; kolejność rodzeństwa według SortOrder, poziomy
    /// z głębokości (jak po edycji w PoTree). Niepoprawne drzewo – InvalidParams (ekran nie zapisze uszkodzonej nakładki).
    /// </summary>
    public static PoTree Tree(IReadOnlyList<PoNode>? nodes)
    {
        nodes ??= [];
        if (nodes.Count > MaxNodes)
            throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Za dużo węzłów ({nodes.Count})");
        var keys = new HashSet<long>();
        foreach (var node in nodes)
            if (!keys.Add(node.Key))
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Powtórzony klucz węzła {node.Key}");
        var byKey = nodes.ToDictionary(n => n.Key);
        foreach (var node in nodes)
        {
            if (node.ParentKey is { } parent && !byKey.ContainsKey(parent))
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Węzeł „{node.Name}” wskazuje nieistniejący węzeł nadrzędny");
            var seen = new HashSet<long> { node.Key };
            for (var p = node.ParentKey; p is { } key; p = byKey[key].ParentKey)
                if (!seen.Add(key))
                    throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Węzeł „{node.Name}” leży sam w sobie (cykl w drzewie)");
        }
        // Kolejność i poziomy jak po edycji w PoTree: rodzeństwo 0..n według SortOrder, Level = głębokość + 1.
        foreach (var group in nodes.GroupBy(n => n.ParentKey))
        {
            var i = 0;
            foreach (var node in group.OrderBy(n => n.SortOrder))
                node.SortOrder = i++;
        }
        var tree = new PoTree(nodes);
        foreach (var (node, depth) in tree.Flatten())
            node.Level = depth + 1;
        return tree;
    }

    /// <summary>Zadania z ekranu – limit jak węzłów (null – bez zmian zadań).</summary>
    public static IReadOnlyList<StructureTask>? Tasks(IReadOnlyList<StructureTask>? list) =>
        list is { Count: > MaxNodes } ? throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Za dużo zadań ({list.Count})") : list;

    public static ObjectivesIssue View(Issue issue) =>
        new(issue.Level == CheckLevel.Error ? "error" : issue.Level == CheckLevel.Warning ? "warning" : "ok", issue.Message, issue.Element);

    private static string Code(string? code) =>
        string.IsNullOrWhiteSpace(code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : code.Trim();
}
