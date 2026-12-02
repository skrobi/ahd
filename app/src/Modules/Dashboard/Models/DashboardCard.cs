namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Karta fazy globalnej (z GlobalCard): ModuleKey – moduł otwierany kliknięciem (Shell.Navigate); Tone – najgorszy stan pigułek.</summary>
public sealed record DashboardCard(string Code, string Tag, string Subtitle, string? ModuleKey, DashboardTone Tone, IReadOnlyList<DashboardPill> Pills);
