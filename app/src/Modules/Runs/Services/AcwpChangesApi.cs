using System.Globalization;
using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Files;
using PzlEv.Shared.Utils.Process;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Modules.Runs.Services;

/// <summary>
/// Dane ekranu „Zmiany ACWP”: uruchomienia programu z danymi (od najnowszego), słowniki (rodzaj kosztu, nazwy cost elementów), koszty
/// uruchomienia (CAS – po narzutach, jak w przebiegu), linie ACTUALS zrzutu.
/// </summary>
public sealed record AcwpData(
    Func<string, IReadOnlyList<RunPinRow>> Pins,
    Func<string, RunDictionaryData> Dictionaries,
    Func<string, long, IReadOnlyList<RunBalanceRow>> Costs,
    Func<RunActualsScope, DateTimeOffset, string, int, RunActualsLines> Lines)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "runs");

    public static AcwpData From(IRunStore store, Func<IProjectProcessSource?> processes) => new(
        project => store.Pins(project, AcwpChangesApi.PinCount)
            .Where(p => p.Rows > 0 && p.Status is not (RunStatuses.Running or RunStatuses.Failed or RunStatuses.Abandoned)).ToList(),
        store.Dictionaries,
        (project, pinId) =>
        {
            var rows = store.Balance(pinId);
            var process = processes()?.For(project) ?? ProjectProcess.Default;
            if (!process.TransformsCosts)
                return rows;
            var (transformed, error) = RunService.Transformed(process, rows);
            if (error is null)
                return transformed;
            Logger.Warning("Zmiany ACWP {Project}: {Error} – dane źródłowe", project, error);
            return rows;
        },
        (scope, asOf, amountField, top) => store.ActualsLines(scope, asOf, amountField, top));
}

/// <summary>
/// Mostek ekranu „Zmiany ACWP” (docs/funkcjonalnosc.md, F06) – od ogółu do szczegółu: Acwp.Overview (porównanie, ACWP razem i rodzaje,
/// wykres przyrostów, skoki), Acwp.Level (poziom drzewa zmian: rodzaj → cost element → element WBS → okres), Acwp.Lines (linie źródłowe pozycji),
/// Acwp.Export (Excel). Obliczenia – AcwpChanges; dane uruchomień w pamięci (kilka ostatnich), porównanie liczone raz na wybór.
/// </summary>
public sealed class AcwpChangesApi(AcwpData data, Func<string, string, string?>? saveExcel = null)
{
    /// <summary>Uruchomienia do wyboru.</summary>
    public const int PinCount = 60;

    /// <summary>Linie źródłowe w odpowiedzi (od największej zmiany).</summary>
    public const int LineCount = 2000;

    /// <summary>Linie jednej strony wczytywane do porównania (wg |kwoty|).</summary>
    public const int LineFetch = 100_000;

    /// <summary>Dane uruchomień trzymane w pamięci.</summary>
    private const int CachedPins = 6;

    private readonly object _gate = new();
    private readonly LinkedList<(long PinId, IReadOnlyList<RunBalanceRow> Rows)> _balances = new();
    private readonly Dictionary<string, RunDictionaryData> _dictionaries = new(StringComparer.OrdinalIgnoreCase);
    private (string Key, AcwpComparison Comparison)? _last;

    public void Register(BridgeRouter router)
    {
        router.Register<AcwpQuery, AcwpOverview>("Acwp.Overview", (q, ct) => Task.Run(() => Overview(q), ct));
        router.Register<AcwpLevelRequest, AcwpLevelView>("Acwp.Level", (r, ct) => Task.Run(() => Level(r), ct));
        router.Register<AcwpLinesRequest, AcwpLinesView>("Acwp.Lines", (r, ct) => Task.Run(() => Lines(r), ct));
        router.Register<AcwpQuery, AcwpExportResult>("Acwp.Export", (q, ct) => Task.Run(() => Export(q), ct));
    }

    /// <summary>Wybór porównania po uzupełnieniu wartości domyślnych.</summary>
    private sealed record Selection(string Project, string Mode, RunPinRow? Before, RunPinRow? After, RunPinRow? PeriodPin, IReadOnlyList<(int Year, int Period)> Periods,
        (int Year, int Period)? BeforePeriod, (int Year, int Period)? AfterPeriod, string? Kind, IReadOnlySet<string>? Wbs, string? CostElement, bool OnlyChanges,
        RunDictionaryData Dictionaries)
    {
        public bool PeriodMode => Mode == AcwpModes.Periods;

        /// <summary>Uruchomienie danych wykresu i linii „jest”.</summary>
        public RunPinRow Source => (PeriodMode ? PeriodPin : After)!;

        public string Key => string.Join("|", Project, Mode, Before?.PinId, After?.PinId, PeriodPin?.PinId, BeforePeriod, AfterPeriod, Kind, CostElement, OnlyChanges,
            Wbs is null ? "" : string.Join(",", Wbs.Order(StringComparer.OrdinalIgnoreCase)));
    }

    public AcwpOverview Overview(AcwpQuery query)
    {
        var project = Project(query);
        var pins = data.Pins(project);
        // Wejście na ekran – słowniki i porównanie od nowa (zmiany Cost Category, nowe uruchomienia).
        lock (_gate)
        {
            _dictionaries[project] = data.Dictionaries(project);
            _last = null;
        }
        if (pins.Count == 0)
            return new AcwpOverview(project, "Program nie ma zakończonych uruchomień przebiegu z danymi – uruchom przebieg na zakładce Przebieg.", query.Mode, [], null, null,
                null, [], null, null, "", "", null, [], null, [], "");
        var s = Select(query, pins);
        var comparison = Compare(s);
        var chart = AcwpChanges.Chart(Costs(s.Source), s.Dictionaries.CostKinds, s.Kind, s.Wbs, s.CostElement, AcwpChanges.JumpFactor);
        var periods = chart.Series.FirstOrDefault()?.Increments.Select(i => i.Label).ToList() ?? [];
        var total = Amount("ACWP razem", comparison.Totals.Sum(t => t.Before), comparison.Totals.Sum(t => t.After));
        return new AcwpOverview(project, null, s.Mode, pins.Select(p => new AcwpPinView(p.PinId, PinLabel(p), p.IsPeriodClose)).ToList(),
            s.Before?.PinId, s.After?.PinId, s.PeriodPin?.PinId, s.Periods.Select(PeriodText).ToList(), s.BeforePeriod is { } bp ? PeriodText(bp) : null,
            s.AfterPeriod is { } ap ? PeriodText(ap) : null,
            s.PeriodMode ? $"Okres {PeriodText(s.BeforePeriod!.Value)}" : PinLabel(s.Before!),
            s.PeriodMode ? $"Okres {PeriodText(s.AfterPeriod!.Value)}" : PinLabel(s.After!),
            total, comparison.Totals.Select(t => Amount(t.Kind, t.Before, t.After)).ToList(),
            chart.Series.Count == 0 ? null : new AcwpChartView(PinLabel(s.Source), periods,
                chart.Series.Select(x => new AcwpSeriesView(x.Kind, x.Increments.Select(i => i.Amount).ToList(), x.Increments.Select(i => i.Average).ToList(),
                    x.Increments.Select(i => i.IsJump).ToList())).ToList(), chart.Cumulative,
                $"Słupki – koszt zaksięgowany w okresie, linia – koszt narastająco na koniec okresu. Skok: przyrost > {AcwpChanges.JumpFactor:0.##} × średni "
                + $"przyrost z {AcwpChanges.IncrementPeriods} poprzednich okresów (jak reguła „Skok przyrostu kosztu”)."),
            chart.Series.SelectMany(x => x.Increments.Where(i => i.IsJump).Select(i => new AcwpJumpView(x.Kind, i.Label, i.Amount, i.Average)))
                .OrderByDescending(j => j.Period, StringComparer.Ordinal).ThenByDescending(j => j.Amount).ToList(),
            Note(s));
    }

    public AcwpLevelView Level(AcwpLevelRequest request)
    {
        var s = Select(request.Query, Pins(request.Query));
        var (level, nodes) = Children(Compare(s).Tree, request.Path);
        var shown = request.Limit is { } limit && limit >= 0 && nodes.Count > limit ? nodes.Take(limit).ToList() : nodes;
        var rest = nodes.Skip(shown.Count).ToList();
        return new AcwpLevelView(level,
            shown.Select(n => new AcwpItemView(n.Label, n.Before, n.After, n.Delta, n.Children.Count > 0)).ToList(),
            rest.Count == 0 ? null : Amount($"pozostałe: {rest.Count} pozycji", rest.Sum(n => n.Before), rest.Sum(n => n.After)), rest.Count,
            Amount(level, nodes.Sum(n => n.Before), nodes.Sum(n => n.After)));
    }

    public AcwpLinesView Lines(AcwpLinesRequest request)
    {
        var s = Select(request.Query, Pins(request.Query));
        var tree = Compare(s).Tree;
        IReadOnlyList<AcwpLineKey> cells;
        string scope;
        if (request.Rest)
        {
            var (level, nodes) = Children(tree, request.Path);
            var rest = nodes.Skip(Math.Max(0, request.Limit ?? 0)).ToList();
            cells = rest.SelectMany(n => n.Cells).ToList();
            scope = $"{level.ToLowerInvariant()} – pozostałe {rest.Count} pozycji";
        }
        else if (request.Path is { Count: > 0 } path)
        {
            var node = Node(tree, path);
            cells = node.Cells;
            scope = $"{node.Level.ToLowerInvariant()} {node.Label}";
        }
        else
        {
            cells = tree.SelectMany(n => n.Cells).ToList();
            scope = "cały zakres porównania";
        }
        if (request.State is { } state && state is not (AcwpLineStates.New or AcwpLineStates.Removed or AcwpLineStates.Changed or AcwpLineStates.Unchanged))
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Stan linii: nowa, usunięta, zmieniona, bez zmian.");

        var sides = s.PeriodMode
            ? new[] { ("było", s.PeriodPin!, AcwpChanges.LineScope(cells, before: true, foldClosing: true)), ("jest", s.PeriodPin!, AcwpChanges.LineScope(cells, before: false, foldClosing: true)) }
            : [("było", s.Before!, AcwpChanges.LineScope(cells, before: true, foldClosing: false)), ("jest", s.After!, AcwpChanges.LineScope(cells, before: false, foldClosing: false))];
        var loaded = sides.Select(side =>
        {
            if (side.Item3 is not { } lineScope)
                return (Side: side.Item1, Rows: (IReadOnlyList<RunActualsLine>)[], Truncated: false);
            var pin = side.Item2;
            var result = data.Lines(new RunActualsScope(pin.PinId, null, lineScope.CostElements, lineScope.Year, lineScope.Period, lineScope.WbsElements),
                pin.FinishedAt ?? pin.StartedAt, pin.AmountField ?? ProjectSettings.DefaultActualsAmount, LineFetch);
            return (Side: side.Item1, Rows: AcwpChanges.InScope(result.Rows, lineScope), Truncated: result.Count > result.Rows.Count);
        }).ToList();
        var all = AcwpChanges.Lines(loaded[0].Rows, loaded[1].Rows, onlyChanges: false);
        var counts = all.GroupBy(l => l.State).ToDictionary(g => g.Key, g => g.Count());
        var matching = all.Where(l => request.State is { } st ? l.State == st : !s.OnlyChanges || l.State != AcwpLineStates.Unchanged).ToList();
        return new AcwpLinesView($"Linie źródłowe – {scope}", cells.Count,
            loaded.Select(l => new AcwpSideView(l.Side, l.Rows.Count, l.Rows.Sum(r => r.Amount ?? 0), l.Truncated)).ToList(),
            counts.GetValueOrDefault(AcwpLineStates.New), counts.GetValueOrDefault(AcwpLineStates.Removed), counts.GetValueOrDefault(AcwpLineStates.Changed),
            counts.GetValueOrDefault(AcwpLineStates.Unchanged), Math.Min(matching.Count, LineCount), matching.Count,
            matching.Take(LineCount).Select(LineView).ToList());
    }

    public AcwpExportResult Export(AcwpQuery query)
    {
        if (saveExcel is null)
            throw new BridgeException("Unavailable", "Zapis do Excela niedostępny na tym ekranie.");
        var s = Select(query, Pins(query));
        var path = saveExcel("Zmiany ACWP do Excela", $"{s.Project}_zmiany_ACWP.xlsx");
        if (path is null)
            return new AcwpExportResult(false, "Anulowano zapis.", null);
        var full = Compare(s);
        var increments = AcwpChanges.Increments(Costs(s.Source), s.Dictionaries.CostKinds, s.Kind, s.Wbs, s.CostElement, AcwpChanges.JumpFactor);
        ExcelTableWriter.WriteSheets(path,
        [
            ("Zmiany", ["Rodzaj", "Cost element", "Element WBS", "Okres", "Było", "Jest", "Zmiana"],
                AcwpChanges.Flatten(full.Tree).Select(r => (IReadOnlyList<object?>)[r.Kind, r.CostElement, r.WbsElement, r.Period, r.Before, r.After, r.Delta])),
            ("Rodzaje", ["Rodzaj", "Było", "Jest", "Zmiana", "Zmiana %"],
                full.Totals.Select(t => (IReadOnlyList<object?>)[t.Kind, t.Before, t.After, t.Delta, t.Percent])),
            ("Przyrosty", ["Rodzaj", "Okres", "Przyrost", "Średni przyrost", "Skok"],
                increments.SelectMany(x => x.Increments.Select(i => (IReadOnlyList<object?>)[x.Kind, i.Label, i.Amount, i.Average, i.IsJump ? "tak" : ""]))),
            ("Opis", ["Opis"], [[$"Zmiany ACWP – {s.Project}"], [Note(s)]]),
        ]);
        return new AcwpExportResult(true, $"Zapisano zmiany ACWP: {Path.GetFileName(path)}.", path);
    }

    /// <summary>Pozycje poziomu pod ścieżką (od największej |zmiany|) i nazwa poziomu; nieznana pozycja – Stale.</summary>
    public static (string Level, IReadOnlyList<AcwpChangeNode> Nodes) Children(IReadOnlyList<AcwpChangeNode> tree, IReadOnlyList<string>? path)
    {
        if (path is not { Count: > 0 })
            return (AcwpChanges.KindLevel, tree);
        var node = Node(tree, path);
        return (node.Children.FirstOrDefault()?.Level ?? NextLevel(node.Level), node.Children);
    }

    private static AcwpChangeNode Node(IReadOnlyList<AcwpChangeNode> tree, IReadOnlyList<string> path)
    {
        AcwpChangeNode? node = null;
        var level = tree;
        foreach (var label in path)
        {
            node = level.FirstOrDefault(n => n.Label == label)
                   ?? throw new BridgeException("Stale", $"Pozycji „{label}” nie ma już w porównaniu – wróć do podsumowania.");
            level = node.Children;
        }
        return node!;
    }

    private static string NextLevel(string level) => level switch
    {
        AcwpChanges.KindLevel => AcwpChanges.CostElementLevel,
        AcwpChanges.CostElementLevel => AcwpChanges.WbsLevel,
        _ => AcwpChanges.PeriodLevel,
    };

    private IReadOnlyList<RunPinRow> Pins(AcwpQuery query)
    {
        var pins = data.Pins(Project(query));
        return pins.Count > 0 ? pins : throw new BridgeException("NotFound", "Program nie ma zakończonych uruchomień przebiegu z danymi.");
    }

    /// <summary>
    /// Wybór z wartościami domyślnymi: „jest” – PinId (wynik kontroli) albo najnowsze; „było” – przy PinId poprzednie uruchomienie innego tygodnia,
    /// inaczej ostatnie uruchomienie wcześniejszego okresu (jak dotychczasowe okno); okres do okresu – dwa ostatnie okresy danych uruchomienia.
    /// Uruchomienie spoza programu – NotFound.
    /// </summary>
    private Selection Select(AcwpQuery query, IReadOnlyList<RunPinRow> pins)
    {
        var project = Project(query);
        if (query.Mode is not (AcwpModes.Runs or AcwpModes.Periods))
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Wariant porównania: runs albo periods.");
        RunPinRow? Find(long? id) => id is { } value ? pins.FirstOrDefault(p => p.PinId == value) ?? throw new BridgeException("NotFound", "Nie ma takiego uruchomienia przebiegu programu.") : null;

        var latest = Find(query.PinId) ?? pins[0];
        var older = pins.SkipWhile(p => p.PinId != latest.PinId).Skip(1).ToList();
        var previous = (query.PinId is not null
                           ? older.FirstOrDefault(p => p.Code != latest.Code)
                           : older.FirstOrDefault(p => string.CompareOrdinal(PeriodOf(p.Code), PeriodOf(latest.Code)) < 0))
                       ?? older.FirstOrDefault() ?? latest;
        var after = Find(query.After) ?? latest;
        var before = Find(query.Before) ?? previous;
        var periodPin = Find(query.PeriodPin) ?? latest;
        RunDictionaryData dictionaries;
        lock (_gate)
            dictionaries = _dictionaries.TryGetValue(project, out var d) ? d : _dictionaries[project] = data.Dictionaries(project);

        IReadOnlyList<(int Year, int Period)> periods = [];
        (int, int)? beforePeriod = null, afterPeriod = null;
        if (query.Mode == AcwpModes.Periods)
        {
            periods = AcwpChanges.PeriodsOf(Costs(periodPin));
            if (periods.Count == 0)
                throw new BridgeException("NotFound", "Uruchomienie nie ma okresów z kosztem.");
            afterPeriod = ParsePeriod(query.AfterPeriod, periods) ?? periods[0];
            beforePeriod = ParsePeriod(query.BeforePeriod, periods) ?? (periods.Count > 1 ? periods[1] : periods[0]);
        }
        var kind = query.Kind is null or "" ? null
            : RunCostKinds.All.Contains(query.Kind) ? query.Kind : throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Rodzaj kosztu: {string.Join(", ", RunCostKinds.All)}.");
        var wbs = query.WbsElements is null ? null : new HashSet<string>(query.WbsElements, StringComparer.OrdinalIgnoreCase);
        return new Selection(project, query.Mode, before, after, periodPin, periods, beforePeriod, afterPeriod, kind, wbs,
            string.IsNullOrWhiteSpace(query.CostElement) ? null : query.CostElement.Trim(), query.OnlyChanges, dictionaries);
    }

    private AcwpComparison Compare(Selection s)
    {
        var key = s.Key;
        lock (_gate)
            if (_last is { } last && last.Key == key)
                return last.Comparison;
        var comparison = s.PeriodMode
            ? AcwpChanges.Periods(Costs(s.PeriodPin!), s.BeforePeriod!.Value, s.AfterPeriod!.Value, s.Dictionaries.CostKinds, s.Dictionaries.CostElementNames, s.Kind, s.Wbs,
                s.OnlyChanges, int.MaxValue, s.CostElement)
            : AcwpChanges.Runs(Costs(s.Before!), Costs(s.After!), s.Dictionaries.CostKinds, s.Dictionaries.CostElementNames, s.Kind, s.Wbs, s.OnlyChanges, int.MaxValue,
                s.CostElement);
        lock (_gate)
            _last = (key, comparison);
        return comparison;
    }

    /// <summary>Koszty uruchomienia – z pamięci (ostatnio używane) albo z bazy.</summary>
    private IReadOnlyList<RunBalanceRow> Costs(RunPinRow pin)
    {
        lock (_gate)
        {
            for (var node = _balances.First; node is not null; node = node.Next)
                if (node.Value.PinId == pin.PinId)
                {
                    _balances.Remove(node);
                    _balances.AddFirst(node);
                    return node.Value.Rows;
                }
        }
        var rows = data.Costs(pin.Project, pin.PinId);
        lock (_gate)
        {
            if (_balances.All(b => b.PinId != pin.PinId))
                _balances.AddFirst((pin.PinId, rows));
            while (_balances.Count > CachedPins)
                _balances.RemoveLast();
        }
        return rows;
    }

    private static string Note(Selection s) =>
        (s.PeriodMode
            ? $"Koszt zaksięgowany w okresie {PeriodText(s.BeforePeriod!.Value)} (było) i {PeriodText(s.AfterPeriod!.Value)} (jest) – {PinLabel(s.PeriodPin!)}."
            : $"Stan narastająco: było – {PinLabel(s.Before!)}, jest – {PinLabel(s.After!)}.")
        + " Koszt brutto bez rozliczenia wychodzącego w walucie kosztów przebiegu (CAS – po narzutach CAS); rodzaj – Cost Category"
        + (s.Wbs is null ? "" : $"; elementy WBS wiersza struktury: {s.Wbs.Count}")
        + (s.CostElement is null ? "" : $"; cost element {s.CostElement}")
        + ". Dane przypięte w uruchomieniach – bez słownika „Wykluczenia” programu, więc ACWP struktury (ostatni import, po wykluczeniach) może się różnić.";

    public static AcwpAmount Amount(string label, decimal before, decimal after) =>
        new(label, before, after, after - before, before == 0 ? null : Math.Round((after - before) / Math.Abs(before) * 100, 1));

    public static string PinLabel(RunPinRow pin) => $"{pin.Code} #{pin.PinNo} – {pin.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm}{pin.ClosingText}";

    private static string PeriodText((int Year, int Period) p) => $"{p.Year}/{p.Period:00}";

    private static (int, int)? ParsePeriod(string? text, IReadOnlyList<(int Year, int Period)> periods)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var parts = text.Split('/');
        if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year)
                              && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var period) && periods.Contains((year, period)))
            return (year, period);
        throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Okres {text} spoza danych uruchomienia.");
    }

    private static string Project(AcwpQuery query) =>
        string.IsNullOrWhiteSpace(query.Project) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu.") : query.Project.Trim();

    // „R-PAF-2026-10-T41” → „2026-10”.
    private static string PeriodOf(string code) => code.Split('-') is { Length: >= 5 } parts ? $"{parts[^3]}-{parts[^2]}" : code;

    private static AcwpLineView LineView(AcwpLineChange c)
    {
        var l = c.Line;
        return new AcwpLineView(c.State, c.Before?.Amount, c.After?.Amount, c.Delta, c.Before?.Quantity, c.After?.Quantity, l.WbsElement, l.CostElement, c.Period,
            l.CreatedOn, l.CostElementName, l.CoObjectName, l.TransactionCurrency, l.ValueTranCurr, l.PartnerObject, l.OriginalMaterial, l.PurchaseOrderNumber,
            l.InvoiceNumber, l.OriginalOrderNumber, l.FileName, l.RowNumber);
    }
}
