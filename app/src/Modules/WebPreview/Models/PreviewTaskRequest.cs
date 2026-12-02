namespace PzlEv.Modules.WebPreview.Models;

/// <summary>Parametry operacji demonstracyjnej (Preview.StartTask): liczba kroków i opcjonalny krok z błędem.</summary>
public sealed record PreviewTaskRequest(int Steps, int? FailAtStep = null);
