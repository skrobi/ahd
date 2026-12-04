namespace PzlEv.Modules.Dashboard.Models;

/// <summary>Wpis dziennika zdarzeń (At – czas wpisu, ekran webowy).</summary>
public sealed record EventItem(string When, string Where, string Who, string Message)
{
    public DateTimeOffset At { get; init; }
}
