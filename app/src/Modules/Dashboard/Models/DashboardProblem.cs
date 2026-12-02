namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Otwarty problem „Wymaga uwagi” (z AttentionItem): Source – import (numer) albo obszar.</summary>
public sealed record DashboardProblem(long ProblemId, DashboardTone Level, string Source, string Text, DateTimeOffset At);
