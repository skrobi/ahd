namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Ekran programu – przegląd (Projects.GetOverview): nagłówek (kod, nazwa, typ, kto i kiedy utworzył), ostatni przebieg,
/// statusy danych i wskaźniki (zakładka Wskaźniki), struktura w liczbach, raport z narzutami CAS (Raporty), foldery.
/// </summary>
public sealed record ProjectOverview(
    string Code,
    string Name,
    string Type,
    string TypeLabel,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    ProjectRunView? LastRun,
    IReadOnlyList<ProjectStatusChip> Statuses,
    IReadOnlyList<KpiGroup> Kpis,
    ProjectStructureStats Structure,
    bool HasBurdenReport,
    ProjectFoldersView Folders,
    DateTimeOffset ReadAt);
