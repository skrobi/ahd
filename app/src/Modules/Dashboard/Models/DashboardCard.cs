namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Karta fazy globalnej (z GlobalCard): ModuleKey – moduł otwierany kliknięciem (openModule w powłoce webowej); Tone – najgorszy stan pigułek.</summary>
public sealed record DashboardCard(string Code, string Tag, string Subtitle, string? ModuleKey, DashboardTone Tone, IReadOnlyList<DashboardPill> Pills);
