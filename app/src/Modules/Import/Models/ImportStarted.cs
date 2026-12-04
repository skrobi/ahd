namespace PzlEv.Modules.Import.Models;

/// <summary>Wynik Import.Run: import uruchomiony w tle (postęp i wynik – zdarzenia Import.*).</summary>
public sealed record ImportStarted(DateTimeOffset StartedAt);
