namespace PzlEv.Modules.WebPreview.Models;

/// <summary>Zdarzenie Preview.Progress: krok operacji demonstracyjnej.</summary>
public sealed record PreviewProgress(string TaskId, int Step, int Steps, string Message);
