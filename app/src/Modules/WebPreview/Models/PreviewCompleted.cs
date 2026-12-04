namespace PzlEv.Modules.WebPreview.Models;

/// <summary>Zdarzenie Preview.Completed (Ok = true) albo Preview.Error (Ok = false, także anulowanie).</summary>
public sealed record PreviewCompleted(string TaskId, bool Ok, bool Cancelled, string Message);
