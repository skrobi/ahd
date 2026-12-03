namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Parametry Projects.GetStructure i Projects.GetOverview: kod programu; Refresh – ponowny odczyt P1S, kosztów i produkcji
/// („Odśwież”); bez niego – struktura wczytana wcześniej w sesji programu (pierwszy odczyt buduje ją od nowa).
/// </summary>
public sealed record StructureRequest(string Code, bool Refresh = false);
