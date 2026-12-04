namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Parametry Projects.ReadStructureFile / Projects.ApplyStructureFile / Projects.ExportStructure / Projects.ImportSources:
/// kod programu; Token – odczytany plik struktury do zapisu (ApplyStructureFile).
/// </summary>
public sealed record StructureFileRequest(string Code, string? Token = null);

/// <summary>
/// Podsumowanie wczytanego arkusza „Struktura” do potwierdzenia (jak okno potwierdzenia ekranu WPF): Token – do
/// Projects.ApplyStructureFile (null – brak zmian albo anulowano wybór pliku), liczby zmian, problemy pliku (pominięte).
/// </summary>
public sealed record StructureFileSummary(
    bool Done, string Message, string? Token, string? FileName, int FileRows, int Rows, int NewWps, int Cams, int Categories, int Budgets,
    IReadOnlyList<string> Problems);

/// <summary>
/// Parametry Projects.ReadObjectivesFile: eksport SAP wczytywany do bieżącego szkicu drzewa (Nodes) – Mode "add" (dołóż
/// nowe elementy – „Dołóż z Excela”) albo "replace" (podmień nakładkę – „Wczytaj Excel”). Zapis – „Zapisz strukturę”.
/// </summary>
public sealed record ObjectivesFileRequest(string Code, string Mode, IReadOnlyList<PoNode>? Nodes);

/// <summary>Wynik Projects.ReadObjectivesFile: drzewo po wczytaniu (null – bez zmian albo błąd pliku), komunikat, liczba dołożonych.</summary>
public sealed record ObjectivesFileResult(bool Done, string Message, IReadOnlyList<PoNode>? Nodes, int Added);

/// <summary>Parametry Projects.AcwpScope: wiersz struktury i kolumna (ACWP, ACWP Hours / Materials / Materials Overhead / Other).</summary>
public sealed record AcwpChangesWebRequest(string Code, string RowId, string Column);

/// <summary>Zakres ekranu „Zmiany ACWP” z wiersza struktury: rodzaj kosztu kolumny (null – ACWP), elementy WBS wiersza z poddrzewem (null – cały program), opis.</summary>
public sealed record AcwpScopeView(string? Kind, IReadOnlyList<string>? WbsElements, string Scope);
