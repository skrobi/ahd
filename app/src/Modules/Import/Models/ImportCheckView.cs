namespace PzlEv.Modules.Import.Models;

/// <summary>Wynik sprawdzenia źródeł (Import.CheckSources, zdarzenie Import.Checked): lokalizacje, pliki, czas sprawdzenia.</summary>
public sealed record ImportCheckView(IReadOnlyList<LocationCheck> Locations, IReadOnlyList<ImportFileView> Files, DateTimeOffset CheckedAt);
