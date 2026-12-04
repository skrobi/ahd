using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Models;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Runs;

/// <summary>Ekran „Zmiany ACWP” – mostek (AcwpChangesApi): wybór domyślny, podsumowanie, poziomy od ogółu do szczegółu, linie źródłowe.</summary>
public sealed class AcwpChangesApiTests
{
    private static RunBalanceRow Row(string wbs, string ce, int period, decimal amount) => new(wbs, ce, 2026, period, false, "PLN", 1, amount, null);

    private static RunPinRow Pin(long id, string code, int no) =>
        new(id, 1, code, "P1", no, new DateTimeOffset(2026, 11, (int)id, 8, 0, 0, TimeSpan.Zero), "u", null, "zakończony", null, 10, null, null, 0, 0, null, null);

    private static RunActualsLine Line(string wbs, string ce, int period, decimal amount, int row) =>
        new(wbs, ce, 2026, period, "f", row, null, amount, null, null, null, null, null, null, null, null, null, null);

    // Od najnowszego: 3 i 2 – tydzień okresu 11, 1 – okres 10.
    private static readonly RunPinRow[] Pins = [Pin(3, "R-P1-2026-11-T47", 2), Pin(2, "R-P1-2026-11-T46", 1), Pin(1, "R-P1-2026-10-T44", 1)];

    private static readonly Dictionary<long, RunBalanceRow[]> Balances = new()
    {
        [1] = [Row("A.1", "51105550", 9, 100m), Row("A.2", "92212550", 9, 50m)],
        [2] = [Row("A.1", "51105550", 9, 100m), Row("A.2", "92212550", 9, 60m)],
        [3] = [Row("A.1", "51105550", 9, 100m), Row("A.1", "51105550", 10, 30m), Row("A.3", "51105550", 10, 70m), Row("A.2", "92212550", 9, 40m)],
    };

    private static AcwpChangesApi Api(IReadOnlyList<RunPinRow>? pins = null, List<RunActualsScope>? queries = null) => new(new AcwpData(
        _ => pins ?? Pins,
        _ => new RunDictionaryData(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["51105550"] = "Materials", ["92212550"] = "Hours" },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["51105550"] = "Materiały" }),
        (_, pinId) => Balances[pinId],
        (scope, _, _, _) =>
        {
            queries?.Add(scope);
            RunActualsLine[] lines = scope.PinId == 1 ? [Line("A.1", "51105550", 9, 100m, 1)] : [Line("A.1", "51105550", 9, 100m, 1), Line("A.1", "51105550", 10, 30m, 2)];
            return new RunActualsLines(lines, lines.Length, lines.Sum(l => l.Amount ?? 0));
        }));

    [Fact]
    public void Overview_compares_latest_with_last_run_of_previous_period_and_sums_kinds()
    {
        var view = Api().Overview(new AcwpQuery("P1"));

        Assert.Null(view.Message);
        Assert.Equal(((long?)1, (long?)3), (view.Before, view.After));
        Assert.Equal((150m, 240m, 90m), (view.Total!.Before, view.Total.After, view.Total.Delta));
        Assert.Equal(60m, view.Total.Percent);
        Assert.Equal(["Hours", "Materials", "Materials Overhead", "Other"], view.Kinds.Select(k => k.Label));
        Assert.NotNull(view.Chart);
        Assert.Equal(12, view.Chart!.Periods.Count);
        Assert.Equal("2026/10", view.Chart.Periods[^1]);
    }

    [Fact]
    public void Result_pin_compares_with_previous_run_of_another_week()
    {
        var view = Api().Overview(new AcwpQuery("P1", PinId: 3));

        Assert.Equal(((long?)2, (long?)3), (view.Before, view.After));
    }

    [Fact]
    public void Levels_go_from_kind_to_cost_element_to_wbs_to_period_with_rest_beyond_limit()
    {
        var api = Api();
        var q = new AcwpQuery("P1");

        var kinds = api.Level(new AcwpLevelRequest(q));
        Assert.Equal("Rodzaj", kinds.Level);
        Assert.Equal(["Materials", "Hours"], kinds.Items.Select(i => i.Label));   // od największej |zmiany|; Other bez zmiany – ukryty

        var ce = api.Level(new AcwpLevelRequest(q, ["Materials"]));
        Assert.Equal("Cost element", ce.Level);
        Assert.Equal("51105550 – Materiały", Assert.Single(ce.Items).Label);

        var wbs = api.Level(new AcwpLevelRequest(q, ["Materials", "51105550 – Materiały"], Limit: 1));
        Assert.Equal("Element WBS", wbs.Level);
        Assert.Equal("A.3", Assert.Single(wbs.Items).Label);
        Assert.Equal(1, wbs.RestCount);
        Assert.Equal(30m, wbs.Rest!.Delta);
        Assert.Equal(100m, wbs.Total.Delta);

        var periods = api.Level(new AcwpLevelRequest(q, ["Materials", "51105550 – Materiały", "A.1"]));
        Assert.Equal("Okres", periods.Level);
        Assert.Equal(["2026/10"], periods.Items.Select(i => i.Label));
        Assert.False(periods.Items[0].HasChildren);
    }

    [Fact]
    public void Unknown_path_is_stale_and_foreign_pin_not_found()
    {
        var api = Api();

        Assert.Equal("Stale", Assert.Throws<BridgeException>(() => api.Level(new AcwpLevelRequest(new AcwpQuery("P1"), ["Travel"]))).Code);
        Assert.Equal("NotFound", Assert.Throws<BridgeException>(() => api.Overview(new AcwpQuery("P1", After: 99))).Code);
        Assert.Equal(BridgeErrorCodes.InvalidParams, Assert.Throws<BridgeException>(() => api.Overview(new AcwpQuery("P1", Kind: "Travel"))).Code);
    }

    [Fact]
    public void Period_mode_defaults_to_two_latest_periods_of_the_run()
    {
        var view = Api().Overview(new AcwpQuery("P1", Mode: AcwpModes.Periods));

        Assert.Equal(["2026/10", "2026/09"], view.Periods);
        Assert.Equal(("2026/09", "2026/10"), (view.BeforePeriod, view.AfterPeriod));
        Assert.Equal((140m, 100m), (view.Total!.Before, view.Total.After));
    }

    [Fact]
    public void No_runs_gives_message_instead_of_comparison()
    {
        var view = Api(pins: []).Overview(new AcwpQuery("P1"));

        Assert.NotNull(view.Message);
        Assert.Null(view.Total);
    }

    [Fact]
    public void Lines_of_item_compare_both_sides_and_count_states()
    {
        var queries = new List<RunActualsScope>();
        var api = Api(queries: queries);
        var q = new AcwpQuery("P1");

        var lines = api.Lines(new AcwpLinesRequest(q, ["Materials", "51105550 – Materiały", "A.1"]));

        Assert.Equal((1, 0, 0, 1), (lines.New, lines.Removed, lines.Changed, lines.Unchanged));
        Assert.Equal("nowa", Assert.Single(lines.Lines).State);   // bez zmian ukryte (OnlyChanges)
        Assert.Equal(30m, lines.Lines[0].Delta);
        Assert.Equal(["było", "jest"], lines.Sides.Select(s => s.Side));

        var unchanged = api.Lines(new AcwpLinesRequest(q, ["Materials", "51105550 – Materiały", "A.1"], State: "bez zmian"));
        Assert.Equal("bez zmian", Assert.Single(unchanged.Lines).State);
        Assert.Equal(BridgeErrorCodes.InvalidParams, Assert.Throws<BridgeException>(() => api.Lines(new AcwpLinesRequest(q, State: "x"))).Code);
    }

    [Fact]
    public void Export_without_dialog_is_unavailable_and_cancel_saves_nothing()
    {
        Assert.Equal("Unavailable", Assert.Throws<BridgeException>(() => Api().Export(new AcwpQuery("P1"))).Code);

        var data = new AcwpData(_ => Pins, _ => new RunDictionaryData(new Dictionary<string, string>(), new Dictionary<string, string>()), (_, id) => Balances[id],
            (_, _, _, _) => new RunActualsLines([], 0, 0));
        Assert.False(new AcwpChangesApi(data, (_, _) => null).Export(new AcwpQuery("P1")).Done);
    }
}
