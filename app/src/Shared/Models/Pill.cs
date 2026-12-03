namespace PzlEv.Shared.Models;

/// <summary>Kolorowa „pigułka” statusu. Poziom (ok, warn, crit, info, ready, stale, accent, muted) wybiera
/// kolor na ekranie webowym.</summary>
public sealed record Pill(string Level, string Text);
