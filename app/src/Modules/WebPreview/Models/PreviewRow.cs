namespace PzlEv.Modules.WebPreview.Models;

/// <summary>Przykładowy wiersz tabeli ekranu demonstracyjnego (Preview.GetRows) – dane stałe, bez bazy.</summary>
public sealed record PreviewRow(int Id, string Name, string Source, PreviewStatus Status, int Rows, DateTimeOffset StartedAt, string User);
