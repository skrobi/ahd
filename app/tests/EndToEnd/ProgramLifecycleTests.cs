using System.Text.Json;
using Dapper;
using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Administration.Models;
using PzlEv.Modules.Administration.Services;
using PzlEv.Modules.Cam.Data;
using PzlEv.Modules.Cam.Models;
using PzlEv.Modules.Cam.Services;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Services;
using PzlEv.Modules.Projects.Data;
using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Utils.Mail;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.EndToEnd;

/// <summary>
/// Spójność całej aplikacji – cykl życia programu na bazie testowej, moduły złożone jak w ModuleCatalog: słowniki globalne
/// (Osoby/CAM, stawki, kursy, parametry produkcji) → program z WBS na kilku poziomach zagnieżdżenia → WP na losowych
/// elementach (tabela struktury przez mostek, reguły CanEdit / WpBlocked) → baseline → ACTUALS z RABIT → operacje AHD (PZLPROD)
/// → przebieg z ETC kilku CAM-ów → kontrola wartości struktury → zamknięcie okresu → kolejny okres z rewizją ACTUALS.
/// </summary>
public sealed class ProgramLifecycleTests : IDisposable
{
    private const string Code = "E2E";
    private static readonly string[] Cams = ["E100001", "E100002", "E100003"];

    private readonly TestServices _services = new();
    private readonly string _root = Directory.CreateTempSubdirectory("pzl-ev-e2e-").FullName;
    private TestDatabase? _database;
    private TestPzlProd? _prod;

    /// <summary>Struktura P1S programu (LOG.WBS): PROJORG AC-X50, elementy do poziomu 4.</summary>
    private static readonly IReadOnlyList<P1sElement> P1s =
    [
        P1sSample.E("00005000", "", 1, "AC-X50", "AC-X50", "Internal Work", "Development", "Rozwój", "Program X50"),
        P1sSample.E("00005001", "00005000", 2, "AC-X50.1", "AC-X50", "Internal Work", "Development", "Rozwój", "Kadłub"),
        P1sSample.E("00005002", "00005001", 3, "AC-X50.1.01", "AC-X50", "Internal Work", "Development", "Rozwój", "Sekcja przednia"),
        P1sSample.E("00005003", "00005002", 4, "AC-X50.1.01.01", "AC-X50", "Internal Work", "Development", "Rozwój", "Montaż"),
        P1sSample.E("00005004", "00005002", 4, "AC-X50.1.01.02", "AC-X50", "Internal Work", "Development", "Rozwój", "Obróbka"),
        P1sSample.E("00005005", "00005000", 2, "AC-X50.2", "AC-X50", "Internal Work", "Development", "Rozwój", "Kabina"),
        P1sSample.E("00005006", "00005005", 3, "AC-X50.2.01", "AC-X50", "Internal Work", "Development", "Rozwój", "Instalacje"),
        P1sSample.E("00005007", "00005005", 3, "AC-X50.2.02", "AC-X50", "Internal Work", "Development", "Rozwój", "Wnętrze"),
    ];

    public void Dispose()
    {
        if (_prod is not null)
        {
            using (var connection = _prod.Sql.Open())
                connection.Execute($"DROP TABLE IF EXISTS {_prod.Sql.Table("vAHDD")}; DROP TABLE IF EXISTS {_prod.Sql.Table("vAHDD_PL_CPI")}; DROP TABLE IF EXISTS {_prod.Sql.Table("vAPD")};");
            _prod.Dispose();
        }
        _database?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // ---------- pomocnicze ----------

    private static DictRow Row(params (string Column, string? Value)[] values) => new(null, null, values.ToDictionary(v => v.Column, v => v.Value));

    private static void SaveGlobal(DictionaryService dictionaries, string code, params DictRow[] rows)
    {
        // Jak edycja w ekranie Słowniki: wiersz o tym samym kluczu zmieniony (wersja – kontrola równoczesnej edycji), nowy – dopisany.
        var spec = GlobalDictionaries.Get(code);
        var keys = spec.Columns.Where(c => c.Key).Select(c => c.Name).ToList();
        var working = dictionaries.Load(spec).ToList();
        foreach (var row in rows)
        {
            var i = working.FindIndex(w => keys.All(k => string.Equals(w[k], row.Values.GetValueOrDefault(k), StringComparison.OrdinalIgnoreCase)));
            if (i < 0)
                working.Add(row);
            else
                working[i] = working[i] with { Values = new Dictionary<string, string?>(working[i].Values).Concat(row.Values).GroupBy(v => v.Key).ToDictionary(g => g.Key, g => g.Last().Value) };
        }
        var outcome = dictionaries.Save(spec, working, [], confirmWarnings: true);
        Assert.True(outcome.Status == SaveStatus.Saved, $"{code}: {outcome.Status} {string.Join("; ", outcome.Issues.Select(i => i.Message))}");
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, object parameters)
    {
        var request = JsonSerializer.Serialize(new { kind = "request", id = "r", method, @params = parameters });
        var response = JsonDocument.Parse((await router.HandleAsync(request))!).RootElement;
        Assert.True(response.GetProperty("ok").GetBoolean(), $"{method}: {response}");
        return response.GetProperty("result");
    }

    private static IReadOnlyList<JsonElement> Rows(JsonElement view) => [.. view.GetProperty("rows").EnumerateArray()];

    private static JsonElement Data(JsonElement gridRow) => gridRow.GetProperty("row");

    private static string? Text(JsonElement row, string property) =>
        row.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : null;

    private static decimal Number(JsonElement row, string property) =>
        row.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDecimal() : 0m;

    private static bool Editable(JsonElement gridRow, string column) => gridRow.GetProperty("editable").EnumerateArray().Any(c => c.GetString() == column);


    /// <summary>Atrapa poczty (Outlook) – wysłane wiadomości.</summary>
    private sealed class Mailbox : IMailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];

        public void Send(string to, string subject, string body) => Sent.Add((to, subject, body));
    }

    /// <summary>Wiersz raportu ACTUALS (układ app/testdata/RABIT): koszt w PLN na elemencie WBS w okresie.</summary>
    private sealed record Cost(string Wbs, string CostElement, decimal Amount, decimal Quantity, int Period, string? Created = null);

    /// <summary>Rozliczenie okresu (cost element „Rozliczeniowy”): saldo kosztów każdego elementu w okresie do 0.</summary>
    private static IEnumerable<Cost> Settle(IEnumerable<Cost> costs, int period, string created) =>
        costs.Where(c => c.Period == period && c.CostElement != Settlement).GroupBy(c => c.Wbs)
            .Select(g => new Cost(g.Key, Settlement, -g.Sum(c => c.Amount), 0m, period, created));

    /// <summary>Koszt brutto (bez rozliczeń) – ACWP struktury i przypiętego przebiegu.</summary>
    private static decimal Gross(IEnumerable<Cost> costs) => costs.Where(c => c.CostElement != Settlement).Sum(c => c.Amount);

    private static void WriteActuals(string path, IEnumerable<Cost> costs)
    {
        static string N(decimal v) => v.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));
        var lines = costs.Select(c => string.Join(";",
            "2DI500", c.Wbs, c.CostElement, c.CostElement switch { Material => "PZL Mat Consump", Settlement => "Rozliczenie WBS", _ => "PZL Machining (W30)" }, "X50", "PLN", N(c.Amount), "PLN", N(c.Amount),
            "USD", N(c.Amount / 4m), N(c.Quantity), "", "", "", "", "", "", "", "2026", c.Created ?? $"2026-{c.Period:00}-25", c.Period.ToString(), ""));
        File.WriteAllLines(path, [string.Join(";", ActualsLayout.Columns), .. lines]);
    }

    private const string Material = "51105550";
    private const string Labor = "92212550";
    private const string Settlement = "69999999";

    /// <summary>Operacje AHD i materiały programu w PZLPROD (układ LOG.vAHDD, LOG.vAHDD_PL_CPI, LOG.vAPD – jak PzlProdProductionTests).</summary>
    private static void Operations(SqlDatabase prod)
    {
        using var connection = prod.Open();
        connection.Execute(
            $"""
            CREATE TABLE {prod.Table("vAHDD")} (PSPNR CHAR(8), SWBS NVARCHAR(40), CPLGR NVARCHAR(10), ARBPL NVARCHAR(10), IPT NVARCHAR(10), STAT NVARCHAR(10),
                GSTRI DATE, LTRMI DATE, DATA_REAL DATE, CATS DECIMAL(18,2), TECH DECIMAL(18,2), TECH_PON DECIMAL(18,2), TECH_DO_PON DECIMAL(18,2),
                DATA_PLAN DATE, R NVARCHAR(4));
            CREATE TABLE {prod.Table("vAHDD_PL_CPI")} (IPT NVARCHAR(10), CzTechPon DECIMAL(18,2), CzRzecz DECIMAL(18,2), DataZakonczeniaOperacji DATE);
            CREATE TABLE {prod.Table("vAPD")} (PSPNR CHAR(8), STATUS NVARCHAR(10), NETWR_USD DECIMAL(18,2), Z_CLO DECIMAL(9,4), MATNR NVARCHAR(40), EINDT_MAX DATE);
            INSERT INTO {prod.Table("vAHDD")} VALUES
                ('00005003', 'Montaż', 'W51', '3622', 'W51', 'DONE', '2026-02-02', '2026-04-30', '2026-04-28', 90, 100, 100, 0, '2026-04-20', '2026'),
                ('00005003', 'Montaż', 'W51', '3622', 'W51', 'OPEN', '2026-05-04', NULL, NULL, 30, 200, 50, 150, '2026-12-15', '2026'),
                ('00005004', 'Obróbka', 'W30', '3010', 'W30', 'OPEN', '2026-03-02', NULL, NULL, 40, 120, 60, 60, '2027-02-15', '2027'),
                ('00005006', 'Instalacje', 'X10', 'K001', 'X10', 'DONE', '2026-01-12', '2026-06-30', '2026-06-30', 20, 20, 20, 0, '2026-06-30', '2026'),
                ('00005007', 'Wnętrze', 'W20', '2010', 'W20', 'OPEN', '2026-07-01', NULL, NULL, 10, 80, 10, 70, '2027-05-30', '2027');
            INSERT INTO {prod.Table("vAHDD_PL_CPI")} VALUES ('W51', 90, 100, DATEADD(MONTH, -2, GETDATE()));
            INSERT INTO {prod.Table("vAPD")} VALUES ('00005003', 'DOST', 1100, 0.10, 'PN-1', '2026-03-15'), ('00005006', 'ZAM', 400, 0, 'PN-2', '2026-11-30'),
                ('00005007', 'DOST', 300, 0, 'PN-3', '2026-08-01');
            """);
    }

    // ---------- scenariusz ----------

    [SqlFact]
    public async Task Program_lifecycle_from_dictionaries_to_closed_period_and_revised_actuals()
    {
        _database = new TestDatabase(presets: true);
        _prod = new TestPzlProd(P1s);
        var app = _services.App(_root, _database.Sql);
        var globals = new DictionaryService(new SqlDictionaryStore(_database.Sql, _services.Clock, _services.User, GlobalDictionaries.Tables), app.Journal);

        // 1. Słowniki globalne: Osoby (CAM-owie), stawki wydziałów, kursy walut, wskaźniki DJK, parametry produkcji.
        SaveGlobal(globals, GlobalDictionaries.Persons,
            Row(("USRID", Cams[0]), ("Imię i nazwisko", "Anna Nowak"), ("E-mail", "anna.nowak@pzl.pl"), ("MPK", "3622")),
            Row(("USRID", Cams[1]), ("Imię i nazwisko", "Jan Lis"), ("E-mail", "jan.lis@pzl.pl"), ("MPK", "3010")),
            Row(("USRID", Cams[2]), ("Imię i nazwisko", "Ewa Kot"), ("E-mail", null), ("MPK", "3622")));
        SaveGlobal(globals, GlobalDictionaries.DepartmentRates,
            Row(("MPK", "3622"), ("Department", "Montaż"), ("Year", "2026"), ("Labor Rate", "100"), ("Overhead", "1.5")),
            Row(("MPK", "3622"), ("Department", "Montaż"), ("Year", "2027"), ("Labor Rate", "110"), ("Overhead", "1.5")),
            Row(("MPK", "3010"), ("Department", "Obróbka"), ("Year", "2026"), ("Labor Rate", "90"), ("Overhead", null)));
        SaveGlobal(globals, GlobalDictionaries.FxRates, Row(("Waluta", "EUR"), ("Od", "2026-01-01"), ("Do", null), ("Kurs", "4.3"), (GlobalDictionaries.CasFxColumn, null)));
        SaveGlobal(globals, GlobalDictionaries.CostCategory,
            Row(("Numer elementu kosztowego", "00" + Settlement), ("Opis", "Rozliczenie WBS"), ("Obszar", "Rozliczenia"), ("Cost Category", "Settlement"),
                ("Rozliczeniowy", "true"), (GlobalDictionaries.CostKindColumn, null)));
        SaveGlobal(globals, GlobalDictionaries.DjkRates, Row(("Grupa stanowisk", "W5"), ("Udział DJK", "0.15"), ("Opis", null)));
        SaveGlobal(globals, GlobalDictionaries.ProductionParameters, Row(("Parametr", GlobalDictionaries.ProductivityMonths), ("Wartość", "12"), ("Opis", null)));

        // 2. Program: WBS na 6 poziomach (z węzłem wirtualnym i elementem z tym samym kodem P1S co nadrzędny).
        var store = new SqlProjectStore(_database.Sql, _services.Clock, _services.User);
        var dictionaries = new SqlDictionaryStore(_database.Sql, _services.Clock, _services.User, [.. GlobalDictionaries.Tables, .. ProjectDictionaries.Tables]);
        var projects = new ProjectService(store, dictionaries, app.Journal, new ProjectFolders(Path.Combine(_root, "Projekty")), new SqlPzlProdSource(_prod.Sql));
        var tree = new PoTree();
        var root = tree.AddElement(null, "2DI500", "Program X50", "AC-X50");
        var hull = tree.AddElement(root.Key, "2DI500001", "Kadłub", "AC-X50.1");
        var front = tree.AddElement(hull.Key, "2DI500001001", "Sekcja przednia", "AC-X50.1.01");
        var group = tree.AddVirtual(front.Key, "Pakiety sekcji");
        var assembly = tree.AddElement(group.Key, "2DI500001001001", "Montaż", "AC-X50.1.01.01");
        tree.AddElement(assembly.Key, "2DI500001001001001", "Montaż – poprawki", "AC-X50.1.01.01");
        tree.AddElement(group.Key, "2DI500001001002", "Obróbka", "AC-X50.1.01.02");
        var cabin = tree.AddElement(root.Key, "2DI500002", "Kabina", "AC-X50.2");
        tree.AddElement(cabin.Key, "2DI500002001", "Instalacje", "AC-X50.2.01");
        tree.AddElement(cabin.Key, "2DI500002002", "Wnętrze", "AC-X50.2.02");
        var created = projects.Create(Code, "Program X50", ProjectTypes.Internal, tree, new Dictionary<string, (string Path, string? Sheet)>());
        Assert.True(created.Created, string.Join("; ", created.Issues.Select(i => $"{i.Element}: {i.Message}")));
        Assert.Equal(6, store.Objectives(Code).Flatten().Max(n => n.Depth) + 1);

        // 3. WP na losowych elementach – tabela struktury przez mostek (jak ekran): zaznaczenie tylko tam, gdzie reguła pozwala.
        var router = new BridgeRouter(ModuleKeys.Projects);
        new StructureApi(projects).Register(router);
        var view = await Call(router, "Projects.GetStructure", new { code = Code, refresh = true });
        // Ziarno losowania WP – stałe (powtarzalny wynik); inne układy: zmienna E2E_SEED.
        var random = new Random(int.Parse(Environment.GetEnvironmentVariable("E2E_SEED") ?? "50"));
        var marked = new List<string>();
        for (var attempt = 0; attempt < 40 && marked.Count < 4; attempt++)
        {
            var candidates = Rows(view).Where(r => Editable(r, StructureEdits.Wp) && Text(Data(r), "wp") is null).ToList();
            if (candidates.Count == 0)
                break;
            var pick = candidates[random.Next(candidates.Count)];
            var person0 = Cams[random.Next(Cams.Length)];
            var saved = await Call(router, "Projects.SaveStructureCells", new
            {
                code = Code,
                edits = new[] { new { rowId = Data(pick).GetProperty("id").GetString(), changes = new Dictionary<string, string?> { [StructureEdits.Wp] = "true", [StructureEdits.Cam] = person0, [StructureEdits.Mpk] = "3622" } } },
            });
            var result = saved.GetProperty("results")[0];
            Assert.True(result.GetProperty("saved").GetBoolean(), result.ToString());
            view = saved.GetProperty("view");
            marked.Add(Text(Data(pick), "wpKey")!);
        }
        Assert.True(marked.Count >= 1, $"zaznaczone WP: {string.Join(", ", marked)}");
        // Jeden WP na ścieżce: żaden wiersz z WP nie leży pod innym WP; wiersz z tym samym kodem co nadrzędny – bez WP.
        var rows = Rows(view).Select(Data).ToList();
        Assert.All(rows.Where(r => Text(r, "wp") is not null), r => Assert.Null(Text(r, "inheritedWp")));
        Assert.All(rows.Where(r => Text(r, "sameCodeAs") is not null), r => Assert.Null(Text(r, "wp")));
        // Wiersz z tym samym kodem P1S co nadrzędny – mostek odrzuca WP (WP zaznacza się w najwyższym wierszu kodu).
        var sameCode = Rows(view).Single(r => Text(Data(r), "sameCodeAs") is not null);
        Assert.False(Editable(sameCode, StructureEdits.Wp));
        var refused = (await Call(router, "Projects.SaveStructureCells", new
        {
            code = Code,
            edits = new[] { new { rowId = Data(sameCode).GetProperty("id").GetString(), changes = new Dictionary<string, string?> { [StructureEdits.Wp] = "true" } } },
        })).GetProperty("results")[0];
        Assert.False(refused.GetProperty("saved").GetBoolean());
        var wpCam = projects.Rows(ProjectDictionaries.WpCam, Code);
        Assert.Equal(marked.Count, wpCam.Count);
        Assert.All(wpCam, r => Assert.Contains(r["CAM"], Cams));
        // 4. Baseline: budżet godzin, materiałów i koszt (BAC) oraz daty każdego WP – komórki tabeli struktury.
        var wpRows = Rows(view).Where(r => Text(Data(r), "wp") is not null).ToList();
        var baseline = wpRows.Select((r, i) => (Wp: Text(Data(r), "wp")!, Id: Data(r).GetProperty("id").GetString()!, Hours: 100m * (i + 1), MaterialBac: 1000m * (i + 1), Bac: 25000m * (i + 1))).ToList();
        Assert.All(wpRows, r => Assert.True(Editable(r, StructureEdits.BacHours) && Editable(r, StructureEdits.Start)));
        var budget = await Call(router, "Projects.SaveStructureCells", new
        {
            code = Code,
            edits = baseline.Select(b => new
            {
                rowId = b.Id,
                changes = new Dictionary<string, string?>
                {
                    [StructureEdits.BacHours] = b.Hours.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    [StructureEdits.BacMaterial] = b.MaterialBac.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    [StructureEdits.Bac] = b.Bac.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    [StructureEdits.Start] = "2026-01-05",
                    [StructureEdits.Finish] = "2027-06-30",
                },
            }).ToArray(),
        });
        Assert.All(budget.GetProperty("results").EnumerateArray(), r => Assert.True(r.GetProperty("saved").GetBoolean(), r.ToString()));
        view = budget.GetProperty("view");
        Assert.Equal(baseline.Sum(b => b.Hours), view.GetProperty("summary").GetProperty("bacHours").GetDecimal());
        Assert.Equal(baseline.Sum(b => b.MaterialBac), view.GetProperty("summary").GetProperty("bacMaterial").GetDecimal());
        Assert.Equal(("2026-01-05", "2027-06-30"), (Text(view.GetProperty("summary"), "start"), Text(view.GetProperty("summary"), "finish")));
        Assert.Equal(baseline.Count, projects.Rows(ProjectDictionaries.ScheduleBudget, Code).Count);

        // 5. ACTUALS: definicja źródła (Administracja), plik w folderze importu (RABIT wyłączony), koszty tylko na elementach pod WP.
        var config = new SourceConfigService(new SqlSourceConfigStore(_database.Sql, _services.Clock, _services.User), app.Journal);
        foreach (var location in config.Locations().Where(l => l.Active))
            Assert.True(config.SaveLocation(new LocationInput(location.LocationId, location.Version, location.Name, location.Path, Active: false)).Success);
        Assert.True(config.SaveDefinition(new DefinitionInput(null, null, "ACTUALS_X50", "ACTUALS_X50_", "Koszty programu X50", ActualsLayout.Parser, true)).Success);
        var covered = Rows(view).Select(Data).Where(r => Text(r, "wbsElement") is not null && (Text(r, "wp") ?? Text(r, "inheritedWp")) is not null)
            .Select(r => Text(r, "wbsElement")!).Distinct().ToList();
        Assert.NotEmpty(covered);
        // Okres 8 zamknięty (rozliczony do 0), okres 9 – w dniach rozliczeń (2 października), jeszcze bez rozliczenia.
        var firstPeriod = covered.SelectMany((wbs, i) => new[] { new Cost(wbs, Labor, 4000m + 500m * i, 40m + 5m * i, 8), new Cost(wbs, Material, 1500m + 100m * i, 0m, 9) }).ToList();
        firstPeriod.AddRange(Settle(firstPeriod, 8, "2026-09-03").ToList());
        Directory.CreateDirectory(app.Config.ImportFolder);
        WriteActuals(Path.Combine(app.Config.ImportFolder, "ACTUALS_X50_01.csv"), firstPeriod);

        // 6. Operacje AHD z PZLPROD (vAHDD, vAPD).
        Operations(_prod.Sql);

        // 7. Moduły jak w ModuleCatalog: Import (źródła), Projekty (procesy, WP CAM-ów, przypisanie kosztów), CAM (estymacje, poczta), Przebiegi.
        var importService = new ImportService(new SqlImportStore(_database.Sql), app);
        ISourceImport imports = new TestSourceImport(importService);
        var mail = new Mailbox();
        CamService? cam = null;
        projects = new ProjectService(store, dictionaries, app.Journal, new ProjectFolders(Path.Combine(_root, "Projekty")), new SqlPzlProdSource(_prod.Sql),
            () => imports, camReview: () => cam is null ? null : new CamReviewSource(cam));
        cam = new CamService(new SqlCamStore(_database.Sql), () => new CamWorkPackagesSource(projects), app, mail);
        var runs = new SqlRunStore(_database.Sql);
        var templates = new RunTemplateService(globals, runs);
        Assert.Equal(SaveStatus.Saved, templates.Save(new RunDefinition("E2E – pełny", ProjectTypes.Internal,
        [
            .. RunDefinitions.StandardSteps.Take(5), RunDefinitions.ActualsApproval(6), RunDefinitions.EtcStart(7, RunConditions.Always),
            RunDefinitions.EtcApproval(8, RunConditions.Always, notify: false), RunDefinitions.Reconciliation(9), RunDefinitions.PeriodClose(10),
        ]), isActive: true).Status);
        var run = new RunService(runs, app, () => imports, () => new ProjectProcessSource(projects), () => new CamReviewSource(cam), () => new CostAssignmentSource(projects));

        // Bez parametrów programu – etap 1 Weryfikacja programu odrzuca przebieg.
        var rejected = run.Execute(Code);
        Assert.StartsWith("zatrzymany – błąd: etap 1", rejected.Summary);
        var verify = runs.Steps(runs.Pins(Code, 1)[0].PinId)[0];
        Assert.Equal((RunActions.Verify, RunStepStatuses.Failed), (verify.Action, verify.Status));

        // Okno „Uzupełnij parametry”: źródło danych i zestaw walutowy ACTUALS zapisane w słownikach programu.
        var context = projects.Context(Code, store.Objectives(Code), projects.Rows(ProjectDictionaries.WpCam, Code), projects.Mapping());
        Assert.Equal(SaveStatus.Saved, projects.SaveDictionary(ProjectDictionaries.Sources, context,
            [Row(("Definicja źródła", "ACTUALS_X50"), ("Opis", null))], [], Code).Status);
        Assert.Equal(SaveStatus.Saved, projects.SaveDictionary(ProjectDictionaries.Settings, context,
            [Row(("Parametr", ProjectSettings.ActualsAmount), ("Wartość", "ValueObjCrcy"), ("Opis", null))], [], Code).Status);

        // Analityk prowadzi przebieg do końca: kontrole z WARNING – potwierdzenie, ACTUALS – zatwierdzenie, Uruchomienie ETC – CAM-owie wysyłają
        // estymacje i „Sprawdź ponownie”, Zatwierdzenie ETC – Finanse zatwierdzają estymacje, Zamknięcie okresu – zatwierdzenie (zamrożenie).
        var today = DateOnly.FromDateTime(_services.Clock.Now.Date);
        var etc = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var wpCams = projects.Rows(ProjectDictionaries.WpCam, Code).Select(r => r["CAM"]!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> Drive(long pinId, decimal hoursPerYear)
        {
            var acted = new List<string>();
            for (var guard = 0; guard < 20; guard++)
            {
                var step = runs.Steps(pinId).FirstOrDefault(s => s.Status != RunStepStatuses.Done);
                if (step is null)
                    return acted;
                Assert.True(step.Status == RunStepStatuses.NeedsAction, Describe(runs, pinId));
                acted.Add(step.Action);
                switch (step.Action)
                {
                    case RunActions.StartEtc:
                        var cycle = cam.Program(Code, cam.Cycle(today, weekly: true)).Cycle;
                        foreach (var person in wpCams)
                        {
                            foreach (var wp in cam.WorkPackages(person).Where(w => w.Project == Code))
                            {
                                var estimate = CamEstimates.New(wp, cycle.Period, today) with { Justification = $"ETC {person} {cycle.Period}", ForecastFinish = new DateOnly(2027, 9, 30) };
                                estimate = estimate with { Lines = [.. estimate.Lines.Select(l => l with { Value = l.Kind == CamLineKinds.Hours ? hoursPerYear : 0m })] };
                                etc[wp.Wp] = estimate.Total(CamLineKinds.Hours);
                                var sent = cam.Save(wp, estimate, submit: true);
                                Assert.True(sent.Ok, sent.Message);
                            }
                        }
                        run.Rerun(pinId, step.StepNo);
                        break;
                    case RunActions.ApproveEtc:
                        foreach (var pending in cam.Pending(cam.Cycle(today, weekly: true)))
                            Assert.True(cam.Approve(pending).Ok);
                        run.Confirm(pinId, step.StepNo, "ETC zatwierdzone przez Finanse");
                        break;
                    default:
                        run.Confirm(pinId, step.StepNo, $"{step.Action} – przejrzane");
                        break;
                }
            }
            Assert.Fail("przebieg nie doszedł do końca: " + Describe(runs, pinId));
            return acted;
        }

        run.Execute(Code);
        var pin = runs.Pins(Code, 1)[0];
        Assert.True(runs.Steps(pin.PinId).Take(3).All(s => s.Status == RunStepStatuses.Done), Describe(runs, pin.PinId));
        Assert.Equal(Gross(firstPeriod), runs.Balance(pin.PinId).Where(b => !b.IsSettlement).Sum(b => b.Amount));
        var acted = Drive(pin.PinId, 50m);
        Assert.Contains(RunActions.ApproveActuals, acted);
        Assert.Contains(RunActions.StartEtc, acted);
        Assert.Contains(RunActions.ApproveEtc, acted);
        Assert.DoesNotContain(RunActions.ClosePeriod, acted);                       // tydzień 40 – w środku okresu, zamknięcie pominięte
        // Powiadomienia CAM: CAM-owie z adresem i wymaganym WP (Ewa Kot bez adresu; WP zakończony w AHD – estymacja niewymagana).
        Assert.Equal(wpCams.Count(c => c != Cams[2] && cam.WorkPackages(c).Any(w => w.Project == Code && !w.Finished)), mail.Sent.Count);
        Assert.All(mail.Sent, m => Assert.Contains(Code, m.Subject));
        Assert.False(runs.Pin(pin.PinId)!.IsFrozen);
        var firstIssues = runs.Issues(pin.PinId).Where(i => i.Level != CheckLevel.Pass).ToList();
        Assert.True(firstIssues.All(i => i.Message.StartsWith("Brak aktywnej lokalizacji RABIT") || i.Message.StartsWith("Etap pominięty")), Describe(runs, pin.PinId));

        // 8. Struktura po przebiegu: ACWP z zatwierdzonego przebiegu, ETC z estymacji CAM, produkcja AHD, wskaźniki EVM.
        view = await Call(router, "Projects.GetStructure", new { code = Code, refresh = true });
        Assert.Equal(baseline.Count, etc.Count);                                    // każdy WP miał estymację swojego CAM-a
        CheckStructure(view, firstPeriod, etc);

        // 9. Kolejny okres – przebieg zamykający: ACTUALS z rewizją zamkniętego okresu (korekta kosztu z okresu 8) i kosztami okresu 10.
        while (!runs.Week(_services.Clock.Now.Date)!.IsClosing)
            _services.Clock.Advance(TimeSpan.FromDays(7));
        today = DateOnly.FromDateTime(_services.Clock.Now.Date);
        // Rewizja: korekta kosztu okresu 8 (po zamknięciu) z ponownym rozliczeniem, rozliczenie okresu 9, koszty okresu 10.
        var revised = firstPeriod.Where(c => c.CostElement != Settlement)
            .Append(new Cost(covered[0], Labor, 750m, 7m, 8, "2026-10-20"))
            .Concat(covered.Select(wbs => new Cost(wbs, Labor, 1000m, 10m, 10))).ToList();
        revised.AddRange([.. Settle(revised, 8, "2026-10-21"), .. Settle(revised, 9, "2026-10-05")]);
        // RABIT: nowa wersja pliku o tej samej nazwie zastępuje poprzednią (CAN_LatestFiles), nowy okres – osobny plik.
        WriteActuals(Path.Combine(app.Config.ImportFolder, "ACTUALS_X50_01.csv"), revised.Where(c => c.Period < 10));
        File.SetLastWriteTimeUtc(Path.Combine(app.Config.ImportFolder, "ACTUALS_X50_01.csv"), DateTime.UtcNow.AddMinutes(1));
        WriteActuals(Path.Combine(app.Config.ImportFolder, "ACTUALS_X50_02.csv"), revised.Where(c => c.Period == 10));
        mail.Sent.Clear();
        run.Execute(Code);
        var closing = runs.Pins(Code, 1)[0];
        Assert.NotEqual(pin.RunId, closing.RunId);                                   // nowy tydzień – nowy przebieg
        Assert.Equal(Gross(revised), runs.Balance(closing.PinId).Where(b => !b.IsSettlement).Sum(b => b.Amount));
        acted = Drive(closing.PinId, 40m);
        Assert.Contains(RunActions.ClosePeriod, acted);
        var issues = runs.Issues(closing.PinId);
        // Porównanie z poprzednim przebiegiem: zmiana salda zamkniętego okresu na elemencie z korektą, odchylenia raport do raportu.
        // Okres 9 rozliczony po poprzednim przebiegu – saldo każdego elementu zamkniętego okresu zmienione do 0 (WARNING do potwierdzenia).
        Assert.Equal(covered.Order(StringComparer.OrdinalIgnoreCase), issues.Where(i => i.CheckName == "Zmiana salda okresu zamkniętego" && i.Level == CheckLevel.Warning)
            .Select(i => i.Element!).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(issues.Where(i => i.CheckName == "Zmiana salda okresu zamkniętego"), i => Assert.Contains(" 2026/09: ", i.Message));
        // Korekta okresu 8 ponownie rozliczona – saldo okresu bez zmian, ale koszt Hours w zamkniętych okresach wyższy o korektę (dane jak w strukturze).
        Assert.Contains(issues, i => i.Level == CheckLevel.Warning && i.Message.StartsWith("Koszt Hours w okresach zamkniętych zmienił się o 750,00"));
        Assert.DoesNotContain(issues, i => i.Level == CheckLevel.Error);
        Assert.Contains(issues, i => i.CheckName == "Największe odchylenia raport do raportu" && i.Details is not null);
        var frozen = runs.Pin(closing.PinId)!;
        Assert.True(frozen.IsFrozen && frozen.IsPeriodClose, Describe(runs, closing.PinId));
        Assert.StartsWith($"Nowe uruchomienie odrzucone – Okres {frozen.Period} zamknięty", run.Execute(Code).Summary);

        // Struktura po zamknięciu: ACWP z przebiegu zamykającego (z korektą), ETC z estymacji cyklu zamykającego.
        view = await Call(router, "Projects.GetStructure", new { code = Code, refresh = true });
        CheckStructure(view, revised, etc);
    }

    /// <summary>
    /// Wartości struktury: ACWP WP = suma kosztów elementów pod WP, rozbicie ACWP na rodzaje, ETC i prognozowany koniec z estymacji CAM,
    /// godziny rzeczywiste z operacji AHD (bez podwójnego liczenia wiersza z tym samym kodem P1S), wskaźniki EVM (CV, SV, CPI, SPI, % wydania).
    /// </summary>
    private static void CheckStructure(JsonElement view, IReadOnlyList<Cost> costs, IReadOnlyDictionary<string, decimal> etc)
    {
        var rows = Rows(view).Select(Data).ToList();
        var wps = rows.Where(r => Text(r, "wp") is not null).ToList();
        Assert.Equal(Gross(costs), wps.Sum(r => Number(r, "acwp")));
        Assert.Equal(Gross(costs), Number(rows.Single(r => Text(r, "parentId") is null), "acwp"));   // korzeń – całe drzewo
        // Godziny CATS operacji AHD według elementu P1S (PSPNR) – tabela vAHDD testu.
        var cats = new Dictionary<string, decimal> { ["AC-X50.1.01.01"] = 120m, ["AC-X50.1.01.02"] = 40m, ["AC-X50.2.01"] = 20m, ["AC-X50.2.02"] = 10m };
        foreach (var r in wps)
        {
            var wp = Text(r, "wp")!;
            Assert.Equal((etc[wp], "2027-09-30"), (Number(r, "etcHours"), Text(r, "forecastFinish")));
            Assert.Equal(Number(r, "acwp"), Number(r, "acwpLabor") + Number(r, "acwpMaterial") + Number(r, "acwpOther"));
            // Kody P1S poddrzewa WP (także WP węzła wirtualnego), każdy kod raz.
            var codes = rows.Where(x => string.Equals(Text(x, "wp") ?? Text(x, "inheritedWp"), wp, StringComparison.OrdinalIgnoreCase) && Text(x, "p1s") is not null)
                .Select(x => Text(x, "p1s")!).Distinct(StringComparer.OrdinalIgnoreCase);
            var expected = codes.Sum(c => cats.GetValueOrDefault(c));
            Assert.True(expected == Number(r, "acHours"), $"WP {wp}: godziny AHD {Number(r, "acHours")}, oczekiwane {expected}");
            var (ev, pv, ac, bac) = (Number(r, "evCost"), Number(r, "pvCost"), Number(r, "acwp"), Number(r, "bac"));
            Assert.Equal(Math.Round(ev - ac, 2), Math.Round(Number(r, "cv"), 2));
            Assert.Equal(Math.Round(ev - pv, 2), Math.Round(Number(r, "sv"), 2));
            if (ac != 0)
                Assert.Equal(Math.Round(ev / ac, 4), Math.Round(Number(r, "cpi"), 4));
            if (pv != 0)
                Assert.Equal(Math.Round(ev / pv, 4), Math.Round(Number(r, "spi"), 4));
            Assert.Equal(Math.Round(ac / bac * 100m, 2), Math.Round(Number(r, "percentSpent"), 2));
        }
    }

    private static string Describe(IRunStore runs, long pinId) =>
        string.Join(" | ", runs.Steps(pinId).Select(s => $"{s.StepNo} {s.Action} {s.Status}")) + " :: " +
        string.Join(" | ", runs.Issues(pinId).Where(i => i.Level != CheckLevel.Pass).Select(i => $"{i.StepNo} {i.Level} {i.Element} {i.Message}"));
}
