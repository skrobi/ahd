namespace PzlEv.Modules.Projects.Models;

/// <summary>Wynik akcji ekranu programu (raport, foldery): Done – wykonano (false – anulowano wybór pliku), komunikat, ścieżka pliku.</summary>
public sealed record ProjectActionResult(bool Done, string Message, string? Path = null);
