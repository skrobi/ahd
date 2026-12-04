namespace PzlEv.Modules.Import.Models;

/// <summary>Problem importu dla ekranu webowego (z Issue albo ProblemRecord): poziom error / warning, treść, miejsce (plik, kolumna).</summary>
public sealed record ImportIssueView(string Level, string Message, string? Element);
