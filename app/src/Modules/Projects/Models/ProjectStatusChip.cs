namespace PzlEv.Modules.Projects.Models;

/// <summary>Status danych programu (zakładka Wskaźniki): tekst, szczegóły (podpowiedź), ton – neutral / warning / error.</summary>
public sealed record ProjectStatusChip(string Key, string Text, string Details, string Tone);
