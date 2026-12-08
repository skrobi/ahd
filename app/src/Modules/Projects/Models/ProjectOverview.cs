namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Ekran programu – przegląd (Projects.GetOverview): nagłówek (kod, nazwa, typ, kto i kiedy utworzył), ostatni przebieg i jego etap
/// (Stage – jak asystent zakładki Przebieg), wskaźniki zapisane po ostatnim zakończonym przebiegu (Indicators; null – program bez
/// zakończonego przebiegu albo przed pierwszym zapisem), raport z narzutami CAS (Raporty), foldery. Bez budowy struktury programu.
/// </summary>
public sealed record ProjectOverview(
    string Code,
    string Name,
    string Type,
    string TypeLabel,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    ProjectRunView? LastRun,
    string? Stage,
    ProjectIndicatorsView? Indicators,
    bool HasBurdenReport,
    ProjectFoldersView Folders,
    DateTimeOffset ReadAt);
