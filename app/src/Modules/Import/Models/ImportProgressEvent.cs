namespace PzlEv.Modules.Import.Models;

/// <summary>Zdarzenie Import.Progress (z ImportProgress): komunikat; BatchId – import rozpoczęty; plik i jego status (etap, potem decyzja).</summary>
public sealed record ImportProgressEvent(string Message, long? BatchId, string? Location, string? FileName, string? Status, DateTimeOffset At);
