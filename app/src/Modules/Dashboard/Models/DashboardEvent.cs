namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Wpis dziennika „Ostatnie zdarzenia” (z EventItem): Where – obszar albo zakres (np. przebieg).</summary>
public sealed record DashboardEvent(DateTimeOffset At, string Where, string Who, string Message);
