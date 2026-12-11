namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Nakładka Performance Objectives do edycji na ekranie webowym (Projects.GetObjectives): węzły, opis struktury P1S (PZLPROD)
/// i zadania (Tasks) pod węzłami.
/// </summary>
public sealed record ObjectivesView(IReadOnlyList<PoNode> Nodes, string MappingInfo, IReadOnlyList<StructureTask> Tasks);
