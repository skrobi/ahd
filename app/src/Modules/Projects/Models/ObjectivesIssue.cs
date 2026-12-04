namespace PzlEv.Modules.Projects.Models;

/// <summary>Wynik kontroli nakładki dla ekranu webowego: poziom error / warning, treść, miejsce (WBS element albo nazwa węzła).</summary>
public sealed record ObjectivesIssue(string Level, string Message, string? Element);
