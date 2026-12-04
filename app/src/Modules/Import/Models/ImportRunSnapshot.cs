namespace PzlEv.Modules.Import.Models;

/// <summary>Stan trwającego importu na tym ekranie (Import.GetState – np. po odświeżeniu widoku): partia, ostatni komunikat, statusy plików.</summary>
public sealed record ImportRunSnapshot(long? BatchId, DateTimeOffset StartedAt, string Message, IReadOnlyList<ImportFileStatus> Files);
