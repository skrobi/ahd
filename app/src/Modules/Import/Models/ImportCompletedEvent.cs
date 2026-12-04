namespace PzlEv.Modules.Import.Models;

/// <summary>
/// Zdarzenie Import.Completed: import zakończony albo przerwany (Cancelled); NotStarted – import nie rozpoczęty (powód);
/// liczby decyzji, podsumowanie i problemy importu.
/// </summary>
public sealed record ImportCompletedEvent(
    long BatchId,
    bool Cancelled,
    string? NotStarted,
    string Summary,
    int Files,
    int Imported,
    int Skipped,
    int Duplicates,
    int Unrecognized,
    int Errors,
    IReadOnlyList<ImportIssueView> Issues);
