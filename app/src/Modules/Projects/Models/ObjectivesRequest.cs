namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Parametry Projects.ValidateObjectives / Projects.SaveObjectives: kod programu i całe drzewo po edycji (węzły z Key, NodeId, Version)
/// oraz zadania pod węzłami (Tasks – rodzic: klucz węzła albo kod P1S; null – zadania bez zmian).
/// </summary>
public sealed record ObjectivesRequest(string Code, IReadOnlyList<PoNode> Nodes, IReadOnlyList<StructureTask>? Tasks = null);
