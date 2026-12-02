using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Mapping;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Strona P1S nakładki (docs/performance-objectives.md, rozdz. 2): kody P1S węzłów to Legacy WBS z Performance
/// Objectives; zakres P1S projektu – te kody i poddrzewa LOG.WBS pod nimi (PZLPROD).
/// </summary>
public static class ObjectivesMapping
{
    /// <summary>Kody P1S węzła: Legacy WBS z Performance Objectives.</summary>
    public static IReadOnlyList<string> CodesOf(PoNode node) =>
        node.LegacyWbs is { Length: > 0 } legacy ? [legacy] : [];

    /// <summary>Prefiks numeru wirtualnego WP węzła bez kodu P1S (V-NodeId; NodeId z globalnej sekwencji – unikalny).</summary>
    public const string VirtualPrefix = "V-";

    /// <summary>
    /// Klucz WP węzła w słowniku „WP i CAM” (kolumna „Element P1S”): kod P1S (Legacy WBS), a węzeł bez kodu P1S (węzeł
    /// wirtualny, element CES bez Legacy WBS) – numer wirtualny V-NodeId (docs/performance-objectives.md, rozdz. 4.1);
    /// węzeł jeszcze niezapisany – null.
    /// </summary>
    public static string? WpKeyOf(PoNode node) =>
        CodesOf(node) is [var code, ..] ? code : node.NodeId is { } id ? VirtualKey(id) : null;

    public static string VirtualKey(long nodeId) => VirtualPrefix + nodeId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Węzeł numeru wirtualnego WP (V-NodeId); null – to nie numer wirtualny.</summary>
    public static long? VirtualNode(string? element) =>
        element is not null && element.StartsWith(VirtualPrefix, StringComparison.OrdinalIgnoreCase)
        && long.TryParse(element.AsSpan(VirtualPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
            ? id : null;

    /// <summary>
    /// Zakres P1S projektu: kody węzłów i elementy LOG.WBS pod nimi (poddrzewa wg PARENT) – pod Legacy WBS
    /// (P1S bywa rozbudowane głębiej niż Legacy WBS z Excela).
    /// </summary>
    public static P1sScope Scope(PoTree tree, P1sInputs inputs)
    {
        var roots = tree.Nodes.Where(n => !n.IsVirtual).SelectMany(CodesOf).ToList();
        var below = new List<(string, string)>();
        if (inputs.P1s is { } p1s)
        {
            // Element LOG.WBS należy do najbliższego kodu węzła nad nim (wspinaczka po PARENT).
            var targets = new Dictionary<string, string>();
            var byCode = p1s.GroupBy(e => MappingKeys.Key(e.WbsElement)).ToDictionary(g => g.Key, g => g.First());
            foreach (var code in roots)
            {
                if (byCode.GetValueOrDefault(MappingKeys.Key(code)) is { } element)
                    targets.TryAdd(MappingKeys.Key(element.Pspnr), element.WbsElement);
            }
            var parents = p1s.GroupBy(e => MappingKeys.Key(e.Pspnr)).ToDictionary(g => g.Key, g => MappingKeys.Key(g.First().Parent));
            foreach (var element in p1s.Where(e => !targets.ContainsKey(MappingKeys.Key(e.Pspnr))))
            {
                var seen = new HashSet<string>();
                var parent = parents.GetValueOrDefault(MappingKeys.Key(element.Pspnr), "");
                while (parent.Length > 0 && seen.Add(parent))
                {
                    if (targets.TryGetValue(parent, out var root))
                    {
                        below.Add((element.WbsElement, root));
                        break;
                    }
                    parent = parents.GetValueOrDefault(parent, "");
                }
            }
        }
        // Numery wirtualne WP węzłów bez kodu P1S – w zakresie programu (WP węzła wirtualnego).
        var virtualKeys = tree.Nodes.Where(n => CodesOf(n).Count == 0 && n.NodeId is not null).Select(n => VirtualKey(n.NodeId!.Value));
        return new P1sScope(roots, below, virtualKeys);
    }

    /// <summary>
    /// Kontrola gotowości – strona P1S nakładki: element CES bez Legacy WBS nie ma kodu P1S – bez godzin z produkcji, WP
    /// tylko z numerem wirtualnym (WARNING); brak PZLPROD – WARNING z powodem.
    /// </summary>
    public static Issue Check(PoTree tree, P1sInputs inputs)
    {
        var elements = tree.Nodes.Where(n => !n.IsVirtual && !string.IsNullOrWhiteSpace(n.WbsElement)).ToList();
        var withoutCode = elements.Where(n => CodesOf(n).Count == 0).Select(n => n.WbsElement!).ToList();
        if (withoutCode.Count > 0)
            return Issue.Warning($"Elementy nakładki bez Legacy WBS – bez godzin z produkcji (WP tylko z numerem wirtualnym): {string.Join(", ", withoutCode.Take(10))}{(withoutCode.Count > 10 ? "…" : "")}", "Strona P1S");
        if (inputs.P1sError is not null)
            return Issue.Warning($"{inputs.P1sError} – zakres P1S bez poddrzew LOG.WBS", "Strona P1S");
        return new Issue(Shared.Models.Pipeline.CheckLevel.Pass, $"Strona P1S: {elements.Count - withoutCode.Count} z {elements.Count} elementów z Legacy WBS");
    }
}
