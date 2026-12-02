using System.Text.Json;
using PzlEv.Modules.Dashboard.Data;
using PzlEv.Modules.Dashboard.Models;
using PzlEv.Modules.Dashboard.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Dashboard;

/// <summary>Ekran webowy Pulpitu: metody mostka na danych IDashboardDataSource (te same co ekran WPF).</summary>
public class DashboardApiTests
{
    private sealed class FakeData : IDashboardDataSource
    {
        public List<long> Resolved { get; } = [];

        public string Eyebrow => "Tydzień 49 · wtorek 02.12.2026 · okres 2026-12";

        public IReadOnlyList<GlobalCard> GlobalCards() =>
        [
            new GlobalCard("Import RABIT", "G1", "Ostatni import #12", [new Pill("ok", "zakończony"), new Pill("warn", "2 nierozpoznane")]) { ModuleKey = ModuleKeys.Import },
            new GlobalCard("Słowniki globalne", "MS SQL", "Bieżące wiersze", [new Pill("muted", "osoby: 0")]),
        ];

        public IReadOnlyList<ZakresCard> ZakresCards() => [];

        public IReadOnlyList<AttentionItem> Attention() =>
        [
            new AttentionItem(7, new Pill("crit", "Import #12"), "ACTUALS: brak kolumny", "02.12 08:00") { At = new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1)) },
            new AttentionItem(5, new Pill("warn", "Słowniki"), "Kurs USD nieaktualny", "01.12 10:00") { At = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(1)) },
        ];

        public void Resolve(long problemId) => Resolved.Add(problemId);

        public IReadOnlyList<EventItem> Events() =>
            [new EventItem("02.12 09:00", "Import", "PZL\\anowak", "Import #12 zakończony") { At = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(1)) }];
    }

    private static (BridgeRouter Router, FakeData Data) Create()
    {
        var data = new FakeData();
        var router = new BridgeRouter(ModuleKeys.Dashboard);
        new DashboardApi(data, new TestServices().Clock).Register(router);
        return (router, data);
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    [Fact]
    public async Task Overview_maps_cards_problems_and_events_with_tones_and_dates()
    {
        var result = (await Call(Create().Router, "Dashboard.GetOverview")).GetProperty("result");

        Assert.Equal("Tydzień 49 · wtorek 02.12.2026 · okres 2026-12", result.GetProperty("eyebrow").GetString());
        var import = result.GetProperty("cards")[0];
        Assert.Equal("import", import.GetProperty("moduleKey").GetString());
        Assert.Equal("warning", import.GetProperty("tone").GetString());   // najgorsza pigułka
        Assert.Equal(["ok", "warning"], import.GetProperty("pills").EnumerateArray().Select(p => p.GetProperty("tone").GetString()));
        var dictionaries = result.GetProperty("cards")[1];
        Assert.Equal(JsonValueKind.Null, dictionaries.GetProperty("moduleKey").ValueKind);
        Assert.Equal("neutral", dictionaries.GetProperty("tone").GetString());

        var problem = result.GetProperty("attention")[0];
        Assert.Equal(7, problem.GetProperty("problemId").GetInt64());
        Assert.Equal("error", problem.GetProperty("level").GetString());
        Assert.Equal("Import #12", problem.GetProperty("source").GetString());
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1)), problem.GetProperty("at").GetDateTimeOffset());

        var entry = result.GetProperty("events")[0];
        Assert.Equal("PZL\\anowak", entry.GetProperty("who").GetString());
        Assert.Equal("Import", entry.GetProperty("where").GetString());
    }

    [Fact]
    public async Task Resolve_marks_problem_through_data_source()
    {
        var (router, data) = Create();

        var ok = await Call(router, "Dashboard.ResolveProblem", """{"problemId":7}""");
        var bad = await Call(router, "Dashboard.ResolveProblem", """{"problemId":0}""");

        Assert.True(ok.GetProperty("result").GetBoolean());
        Assert.Equal([7L], data.Resolved);
        Assert.Equal(BridgeErrorCodes.InvalidParams, bad.GetProperty("error").GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("ok", DashboardTone.Ok)]
    [InlineData("crit", DashboardTone.Error)]
    [InlineData("warn", DashboardTone.Warning)]
    [InlineData("stale", DashboardTone.Warning)]
    [InlineData("info", DashboardTone.Info)]
    [InlineData("muted", DashboardTone.Neutral)]
    [InlineData("nieznany", DashboardTone.Neutral)]
    public void Pill_levels_map_to_tones(string level, DashboardTone tone) => Assert.Equal(tone, DashboardApi.Tone(level));
}
