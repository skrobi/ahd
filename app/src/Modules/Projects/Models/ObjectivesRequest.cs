namespace PzlEv.Modules.Projects.Models;

/// <summary>Parametry Projects.ValidateObjectives / Projects.SaveObjectives: kod programu i całe drzewo po edycji (węzły z Key, NodeId, Version).</summary>
public sealed record ObjectivesRequest(string Code, IReadOnlyList<PoNode> Nodes);
