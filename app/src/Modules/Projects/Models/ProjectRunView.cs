namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Ostatnie uruchomienie przebiegu programu na liście Programy (ekran webowy, z RunPinRow): opis (kod, numer, stan),
/// status, czasy, liczby błędów i ostrzeżeń, podsumowanie (podpowiedź), Running – trwa.
/// </summary>
public sealed record ProjectRunView(string Label, string Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, int Errors, int Warnings, string? Summary, bool Running);
