namespace PzlEv.Modules.Projects.Models;

/// <summary>Wiersz tabeli struktury dla ekranu webowego: dane wiersza i kolumny, które wolno w nim zmienić (StructureEdits.CanEdit).</summary>
public sealed record StructureGridRow(StructureRow Row, IReadOnlyList<string> Editable);
