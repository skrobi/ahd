using PzlEv.Modules.Cam.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.Cam.Services;

/// <summary>
/// Kontrakt ICamReview (etap przebiegu „Estymacje CAM”, kolory struktury programu): estymacje programu w cyklu i decyzje finansisty
/// przez CamService – zatwierdzenie, zwrot, ponowne otwarcie; estymacja zmieniona od wczytania listy – odmowa (CamService.Decide).
/// </summary>
public sealed class CamReviewSource(CamService service) : ICamReview
{
    public CamCycle Cycle(DateOnly day, bool weekly = false) => service.Cycle(day, weekly);

    public CamCycle CycleOf(string code) => service.CycleOf(code);

    public CamNotifyResult Notify(string project, CamCycle cycle, long? pinId, bool resend) => service.Notify(project, cycle, pinId, resend);

    public IReadOnlyList<CamNotification> Notifications(string project, string cycle) => service.Notifications(project, cycle);

    public CamReview Program(string project, CamCycle cycle) => service.Program(project, cycle);

    public IReadOnlyList<CamReviewItem> Saved(string project, string period) => service.Saved(project, period);

    public CamDecision Approve(CamReviewItem item) => Decision(item, service.Decide(item, service.Approve));

    public CamDecision Return(CamReviewItem item, string note) => Decision(item, service.Decide(item, e => service.Return(e, note)));

    public CamDecision Reopen(CamReviewItem item, string comment) => Decision(item, service.Decide(item, e => service.Reopen(e, comment)));

    public CamReviewDetail? Detail(CamReviewItem item) =>
        service.Detail(item.Project, item.Wp, item.Period, item.Cam) is { } detail
            ? new CamReviewDetail(
                [.. detail.Estimate.Lines.OrderBy(l => l.Kind).ThenBy(l => l.Year).Select(l => new CamReviewLine(l.Kind, l.Year, l.Proposal, l.Value))],
                detail.Estimate.ForecastStart, detail.Estimate.ForecastFinish, detail.Estimate.Justification,
                [.. detail.History.Select(h => new CamReviewEvent(h.At, h.By, h.Status, h.Summary, h.Comment))])
            : null;

    public CamDecision Correct(CamReviewItem item, IReadOnlyList<CamReviewLine> lines, string comment) =>
        Decision(item, service.Decide(item, e => service.Correct(e, [.. lines.Select(l => new CamEstimateLine(l.Kind, l.Year, l.Proposal, l.Value))], comment)));

    public CamDecision NewRound(string project, CamCycle cycle, string comment)
    {
        var outcome = service.NewRound(project, cycle, comment);
        return new CamDecision(outcome.Ok, outcome.Message);
    }

    private static CamDecision Decision(CamReviewItem item, CamOutcome outcome) =>
        new(outcome.Ok, outcome.Message, outcome.Estimate is { } saved ? CamService.Item(saved, item.Name, item.Required) : null);
}
