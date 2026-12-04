namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Pulpit dla ekranu webowego (Dashboard.GetOverview): nagłówek, karty faz globalnych, otwarte problemy, dziennik.</summary>
public sealed record DashboardOverview(
    string Eyebrow,
    IReadOnlyList<DashboardCard> Cards,
    IReadOnlyList<DashboardProblem> Attention,
    IReadOnlyList<DashboardEvent> Events,
    DateTimeOffset ReadAt);
