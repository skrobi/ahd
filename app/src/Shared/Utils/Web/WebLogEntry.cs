namespace PzlEv.Shared.Utils.Web;

/// <summary>Wpis logu z ekranu webowego (App.Log): błąd JavaScript, nieobsłużony błąd wywołania – trafia do logu aplikacji.</summary>
public sealed record WebLogEntry(string Level, string Message, string? Detail = null);
