using PzlEv.Modules.Dashboard.Data;
using PzlEv.Modules.Dashboard.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Dashboard.Services;

/// <summary>
/// Metody mostka ekranu webowego Pulpitu (docs/architektura.md, rozdz. 5.4) – te same dane i ta sama akcja co ekran WPF
/// (IDashboardDataSource / SqlDashboardData): Dashboard.GetOverview, Dashboard.ResolveProblem. Przejście z karty do
/// modułu – metoda wspólna Shell.Navigate.
/// </summary>
public sealed class DashboardApi(IDashboardDataSource data, IClock clock)
{
    public void Register(BridgeRouter router)
    {
        router.Register("Dashboard.GetOverview", _ => Task.FromResult(Overview()));
        router.Register<ResolveProblemRequest, bool>("Dashboard.ResolveProblem", (request, _) =>
        {
            if (request.ProblemId <= 0)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, "Niepoprawny numer problemu");
            data.Resolve(request.ProblemId);
            return Task.FromResult(true);
        });
    }

    public DashboardOverview Overview() => new(
        data.Eyebrow,
        data.GlobalCards().Select(Card).ToList(),
        data.Attention().Select(a => new DashboardProblem(a.ProblemId, Tone(a.Tag.Level), a.Tag.Text, a.Text, a.At)).ToList(),
        data.Events().Select(e => new DashboardEvent(e.At, e.Where, e.Who, e.Message)).ToList(),
        clock.Now);

    private static DashboardCard Card(GlobalCard card)
    {
        var pills = card.Pills.Select(p => new DashboardPill(Tone(p.Level), p.Text)).ToList();
        var worst = pills.Count == 0 ? DashboardTone.Neutral : pills.Max(p => p.Tone);
        return new DashboardCard(card.Code, card.Tag, card.Subtitle, card.ModuleKey, worst, pills);
    }

    /// <summary>Poziom pigułki (Pill.Level) → ton ekranu; nieznany – neutralny.</summary>
    public static DashboardTone Tone(string level) => level switch
    {
        "ok" => DashboardTone.Ok,
        "info" or "ready" or "accent" => DashboardTone.Info,
        "warn" or "stale" => DashboardTone.Warning,
        "crit" => DashboardTone.Error,
        _ => DashboardTone.Neutral,
    };
}
