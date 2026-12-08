namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Treść zakładki Wskaźniki zapisana po zakończonym uruchomieniu przebiegu (RUN_Indicators.Payload, JSON – migracja 066):
/// opis uruchomienia (kod #numer) i jego stan, chwila odczytu danych, statusy danych („Skąd są dane”), kafelki wskaźników
/// i struktura w liczbach.
/// </summary>
public sealed record IndicatorsPayload(
    string RunLabel,
    string RunStatus,
    DateTimeOffset DataAt,
    IReadOnlyList<ProjectStatusChip> Statuses,
    IReadOnlyList<KpiGroup> Kpis,
    ProjectStructureStats Structure);

/// <summary>Wiersz RUN_Indicators: uruchomienie, kiedy i kto zapisał, treść (JSON <see cref="IndicatorsPayload"/>).</summary>
public sealed record SavedIndicators(long PinId, DateTimeOffset SavedAt, string SavedBy, string Payload);

/// <summary>
/// Zakładka Wskaźniki ekranu programu (Projects.GetOverview): wskaźniki ostatniego zakończonego uruchomienia przebiegu
/// (zapisane – <see cref="IndicatorsPayload"/>), kiedy i kto je zapisał; Note – np. „trwa nowszy przebieg, wskaźniki z poprzedniego”.
/// </summary>
public sealed record ProjectIndicatorsView(
    long PinId,
    string RunLabel,
    string RunStatus,
    DateTimeOffset DataAt,
    DateTimeOffset SavedAt,
    string SavedBy,
    IReadOnlyList<ProjectStatusChip> Statuses,
    IReadOnlyList<KpiGroup> Kpis,
    ProjectStructureStats Structure,
    string? Note);
