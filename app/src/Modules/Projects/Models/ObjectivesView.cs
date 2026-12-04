namespace PzlEv.Modules.Projects.Models;

/// <summary>Nakładka Performance Objectives do edycji na ekranie webowym (Projects.GetObjectives): węzły i opis struktury P1S (PZLPROD).</summary>
public sealed record ObjectivesView(IReadOnlyList<PoNode> Nodes, string MappingInfo);
