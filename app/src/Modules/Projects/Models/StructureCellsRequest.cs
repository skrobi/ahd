namespace PzlEv.Modules.Projects.Models;

/// <summary>Parametry Projects.SaveStructureCells: zmiany komórek wierszy tabeli struktury (Id wiersza → kolumna → wartość; pusta – wyczyszczenie).</summary>
public sealed record StructureCellsRequest(string Code, IReadOnlyList<StructureCellEdit> Edits);

/// <summary>Zmiany jednego wiersza.</summary>
public sealed record StructureCellEdit(string RowId, IReadOnlyDictionary<string, string?> Changes);
