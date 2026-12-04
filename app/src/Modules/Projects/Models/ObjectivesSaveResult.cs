namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Wynik Projects.SaveObjectives: Saved – zapisano; Issues – kontrole (ERROR blokuje zapis); Conflict – zapis odrzucony,
/// bo ktoś zmienił nakładkę w międzyczasie; liczby nowych, zmienionych i usuniętych węzłów.
/// </summary>
public sealed record ObjectivesSaveResult(bool Saved, IReadOnlyList<ObjectivesIssue> Issues, string? Conflict, int Added, int Updated, int Removed);
