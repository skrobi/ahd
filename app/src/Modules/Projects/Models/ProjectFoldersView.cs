namespace PzlEv.Modules.Projects.Models;

/// <summary>Zakładka Foldery (ekran webowy): ścieżka, podgląd struktury folderów, stan na dysku, treść zgłoszenia do IT.</summary>
public sealed record ProjectFoldersView(string Path, string Preview, string CheckLevel, string CheckMessage, string ItRequest);
