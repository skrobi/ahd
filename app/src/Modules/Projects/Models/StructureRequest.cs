namespace PzlEv.Modules.Projects.Models;

/// <summary>Parametry Projects.GetStructure: kod programu; Refresh – ponowny odczyt P1S, kosztów i produkcji („Odśwież P1S i koszty”).</summary>
public sealed record StructureRequest(string Code, bool Refresh = false);
