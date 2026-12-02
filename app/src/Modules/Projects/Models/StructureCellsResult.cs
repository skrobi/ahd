namespace PzlEv.Modules.Projects.Models;

/// <summary>Wynik Projects.SaveStructureCells: wynik każdego wiersza (zapisany albo powód) i tabela po zapisie.</summary>
public sealed record StructureCellsResult(IReadOnlyList<StructureEditResult> Results, StructureView View);
