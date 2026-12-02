namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Kolor stanu na ekranie webowym (poziomy Pill: ok, warn, crit, info, … → tony StatusBadge).</summary>
public enum DashboardTone
{
    Neutral,
    Ok,
    Info,
    Warning,
    Error,
}
