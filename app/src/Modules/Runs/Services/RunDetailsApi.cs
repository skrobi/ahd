using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Files;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Modules.Runs.Services;

/// <summary>
/// Dane szczegółów przebiegu programu: uruchomienia i wyniki z magazynu przebiegów, opis
/// przebiegu programu, zakres i zmiany po przypięciu, dziennik, linie ACTUALS, „Otwórz zamknięcie” i estymacje CAM (kontrakt ICamReview).
/// </summary>
public sealed record RunDetailsData(
    Func<string, int, IReadOnlyList<RunPinRow>> Pins,
    Func<long, RunPinRow?> Pin,
    Func<long, IReadOnlyList<RunStepRow>> Steps,
    Func<long, IReadOnlyList<RunIssueRow>> Issues,
    Func<long, RunDefinition?> Definition,
    Func<string, string> Assigned,
    Func<IReadOnlyList<RunRule>> Rules,
    Func<RunPinRow, string> Scope,
    Func<RunPinRow, DateTimeOffset, string?> PinChanges,
    Func<string, IReadOnlyList<JournalEntry>> Log,
    Func<RunPinRow, string, IReadOnlyCollection<string>> CostElementsOfKind,
    Func<RunActualsScope, DateTimeOffset, string, int, RunActualsLines> Lines,
    Func<string, bool> IsRunning,
    Func<string, long, string, Task<string?>> Reopen,
    Func<RunPinRow, string> CamCycle,
    Func<ICamReview?> Cams)
{
    /// <summary>Dane z magazynu przebiegów; dziennik, „trwa”, „Otwórz zamknięcie” – przez przebieg w tle (RunLauncher).</summary>
    public static RunDetailsData From(IRunStore store, Func<string, IReadOnlyList<JournalEntry>> log, Func<string, bool> isRunning,
        Func<string, long, string, Task<string?>> reopen, Func<ICamReview?> cams) => new(
        store.Pins,
        store.Pin,
        store.Steps,
        store.Issues,
        pinId => RunWorkflowEngine.Deserialize(store.DefinitionOf(pinId)),
        project => AssignedText(store, project),
        store.Rules,
        pin =>
        {
            var (closedBefore, today) = RunService.Periods(store.RunWeek(pin.RunId).Period, pin.StartedAt.LocalDateTime.Date);
            var previous = RunService.Comparable(store, pin);
            return $"Uruchomienie {pin.Code} #{pin.PinNo}: bieżący okres {today.Year}/{today.Period:00}, okresy zamknięte przed {closedBefore.Year}/{closedBefore.Period:00}; "
                   + (previous is null ? "bez poprzedniego przebiegu do porównania" : $"porównanie z {previous.Code} #{previous.PinNo}");
        },
        (pin, pinnedAt) => RunOverview.ChangesSincePin(pin, pinnedAt, store.PinFiles(pin.Project, DateTimeOffset.Now), store.DictionaryChanges(pin.Project, pinnedAt)),
        log,
        (pin, kind) =>
        {
            var kinds = store.Dictionaries(pin.Project).CostKinds;
            return store.Balance(pin.PinId).Where(r => r.CostElement.Length > 0 && RunCostKinds.Of(r, kinds) == kind)
                .Select(r => r.CostElement).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        },
        store.ActualsLines,
        isRunning,
        reopen,
        pin =>
        {
            var week = store.RunWeek(pin.RunId);
            var definition = RunWorkflowEngine.Deserialize(store.DefinitionOf(pin.PinId)) ?? RunDefinitions.BuiltIn;
            return RunDefinitions.CamWeekly(definition) ? CamCycles.Week(week.Year, week.Week) : week.Period;
        },
        cams);

    /// <summary>Przebieg programu: szablon wybrany w Konfiguracji albo domyślny dla typu (tekst jak panel WPF).</summary>
    private static string AssignedText(IRunStore store, string project)
    {
        var (headers, steps, elements) = store.DefinitionRows();
        var assigned = store.AssignedDefinition(project);
        var definition = RunDefinitions.For(headers, steps, elements, assigned, store.ProjectType(project) ?? "");
        return definition.BuiltIn ? $"Przebieg: definicja wbudowana ({definition.Steps.Count} etapów) – brak aktywnych szablonów (ekran Przebiegi)."
            : $"Przebieg: „{definition.Code}” ({definition.Steps.Count} etapów) – "
              + (assigned is null ? $"domyślny dla typu programu; wybór – Konfiguracja → Parametry programu → {ProjectSettings.RunDefinition}."
                  : RunDefinitions.IsAssigned(definition.Id, definition.Code, assigned) ? "wybrany w Konfiguracji programu."
                  : $"wybrany „{RunDefinitions.AssignedName(headers, assigned)}” jest nieaktywny albo bez etapów, obowiązuje domyślny dla typu.");
    }
}

/// <summary>
/// Szczegóły przebiegu programu na zakładce Przebieg ekranu webowego (dotąd panel przebiegu WPF; docs/pipeline-fazy.md,
/// rozdz. 4.2): Runs.Details (opis, etapy, dziennik, macierz kontroli), Runs.Cell (wyniki komórki macierzy), Runs.StepResults (reguły
/// etapu), Runs.Rule (wynik reguły wiersz po wierszu), Runs.Lines (linie ACTUALS wiersza), Runs.Export (do Excela), Runs.Reopen
/// („Otwórz zamknięcie”), Runs.Cam / CamDecision / CamResend (etap „Zatwierdzenie ETC”). Uruchomienie spoza programu – NotFound; akcje –
/// jak w panelu WPF (ostatnie, niezamrożone uruchomienie, przebieg nie trwa).
/// </summary>
public sealed class RunDetailsApi(RunDetailsData data, Func<string, string, string?>? saveExcel = null)
{
    private static readonly ILogger Logger = Log.ForContext("Module", "runs");

    /// <summary>Uruchomienia na liście i w macierzy kontroli (jak panel WPF).</summary>
    public const int PinCount = 20;
    public const int MatrixPins = 8;
    public const int LineCount = 500;
    private const int ExportLines = 100_000;

    /// <summary>Najkrótszy komentarz nowej rundy estymacji (jak uwaga zwrotu w module CAM).</summary>
    private const int MinComment = 10;

    public void Register(BridgeRouter router)
    {
        router.Register<RunDetailsRequest, RunDetailsView>("Runs.Details", (r, ct) => Task.Run(() => Details(r), ct));
        router.Register<RunCellRequest, RunCellView>("Runs.Cell", (r, ct) => Task.Run(() => Cell(r), ct));
        router.Register<RunStepResultsRequest, IReadOnlyList<RunRuleSummary>>("Runs.StepResults", (r, ct) => Task.Run(() => StepResults(r), ct));
        router.Register<RunRuleRequest, RunRuleView>("Runs.Rule", (r, ct) => Task.Run(() => Rule(r), ct));
        router.Register<RunLinesRequest, RunLinesView>("Runs.Lines", (r, ct) => Task.Run(() => Lines(r), ct));
        router.Register<RunExportRequest, RunExportResult>("Runs.Export", (r, ct) => Task.Run(() => Export(r), ct));
        router.Register<RunReopenRequest, RunReopenResult>("Runs.Reopen", (r, _) => Reopen(r));
        router.Register<RunCamRequest, RunCamView>("Runs.Cam", (r, ct) => Task.Run(() => Cam(r, null), ct));
        router.Register<RunCamDecisionRequest, RunCamView>("Runs.CamDecision", (r, ct) => Task.Run(() => CamDecision(r), ct));
        router.Register<RunCamRequest, RunCamView>("Runs.CamResend", (r, ct) => Task.Run(() => CamResend(r), ct));
        router.Register<RunCamDetailRequest, RunCamDetailView>("Runs.CamDetail", (r, ct) => Task.Run(() => CamDetail(r), ct));
        router.Register<RunCamRoundRequest, RunCamView>("Runs.CamNewRound", (r, ct) => Task.Run(() => CamNewRound(r), ct));
    }

    public RunDetailsView Details(RunDetailsRequest r)
    {
        var project = Code(r.Project);
        var pins = data.Pins(project, PinCount);
        var pin = r.PinId is { } id ? Owned(project, id) : pins.FirstOrDefault();
        var matrixPins = pins.Where(p => p.Status != RunStatuses.Running).Take(MatrixPins).ToList();
        var issues = matrixPins.ToDictionary(p => p.PinId, p => data.Issues(p.PinId));
        var matrix = RunOverview.Matrix(matrixPins, issues, [.. data.Rules().Select(x => x.Name)]);
        var columns = matrix.Columns.Select(c => new RunMatrixColumnView(c.PinId, c.Label, c.Detail)).ToList();
        var rows = matrix.Rows.Select(row => new RunMatrixRowView(row.CheckName,
            row.Cells.Select(c => new RunMatrixCellView(c.PinId, c.Level is { } level ? Level(level, c.Infos > 0) : null, c.Text)).ToList())).ToList();
        var assigned = data.Assigned(project);
        if (pin is null)
            return new RunDetailsView(null, assigned, "", "", null, [], [], columns, rows, false, "");
        var steps = data.Steps(pin.PinId);
        var definition = data.Definition(pin.PinId);
        var infos = steps.Select(s =>
        {
            var step = definition?.Steps.FirstOrDefault(d => d.No == s.StepNo);
            var gate = step is null ? "" : step.NeedsApproval ? "zatwierdzenie ręczne" : step.Action == RunActions.Checks ? $"WARNING – {step.WarningGate.ToLowerInvariant()}" : "";
            return new RunStepInfo(s.StepNo, gate, step?.Description);
        }).ToList();
        var text = definition is null
            ? $"{pin.Code} #{pin.PinNo} – {pin.Status} (uruchomienie sprzed przebiegu etapowego – wyniki bez podziału na etapy)"
            : $"{pin.Code} #{pin.PinNo} – {pin.Status}; definicja „{definition.Code}” ({definition.Steps.Count} etapów); {pin.Summary}";
        // Zmiany po przypięciu – tylko ostatnie uruchomienie, nie w toku (błąd odczytu – bez informacji, jak panel WPF).
        string? changes = null;
        if (pins.Count > 0 && pins[0].PinId == pin.PinId && pin.Status != RunStatuses.Running
            && steps.FirstOrDefault(s => s.Action == RunActions.Pin) is { Status: RunStepStatuses.Done, FinishedAt: { } pinnedAt })
            try
            {
                changes = data.PinChanges(pin, pinnedAt);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Warning(ex, "Zmiany po przypięciu {Pin}", pin.PinId);
            }
        var log = data.Log(pin.Code).Select(e => new RunLogEntry(e.At, e.User, e.Message)).ToList();
        return new RunDetailsView(pin.PinId, assigned, text, data.Scope(pin), changes, infos, log, columns, rows,
            pin.IsFrozenPin && !data.IsRunning(project), pin.FrozenText);
    }

    public RunCellView Cell(RunCellRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        var issues = data.Issues(pin.PinId).Where(i => i.CheckName == r.Check)
            .OrderBy(i => i.Level == CheckLevel.Error ? 0 : i.Level == CheckLevel.Warning ? 1 : 2).ThenBy(i => i.Id)
            .Select(i => Item(i, project)).ToList();
        var errors = issues.Count(i => i.Level == "ERROR");
        var warnings = issues.Count(i => i.Level == "WARNING");
        var text = errors > 0 ? $"{errors} ERROR" : warnings > 0 ? $"{warnings} WARNING" : issues.Count > 0 ? "OK" : "–";
        return new RunCellView($"{r.Check} – {pin.Code} #{pin.PinNo}: {text}", issues);
    }

    public IReadOnlyList<RunRuleSummary> StepResults(RunStepResultsRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        return RunOverview.RuleResults(StepIssues(pin, r.StepNo))
            .Select(x => new RunRuleSummary(x.Name, Level(x.Level, x.LevelText == "INFO"), x.LevelText, x.Problems)).ToList();
    }

    public RunRuleView Rule(RunRuleRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        var (result, table) = Result(pin, r.StepNo, r.Rule);
        var rule = data.Rules().FirstOrDefault(x => string.Equals(x.Name, result.Name, StringComparison.OrdinalIgnoreCase));
        var (context, used) = Context(rule);
        return new RunRuleView(result.Name, context, used, data.Scope(pin), table.Columns, table.Columns.Where(c => table.Numeric?.Contains(c) == true).ToList(),
            table.Rows.Select((row, i) => new RunResultRowView(i, row.LevelText, row.Problem, row.Hint, row.Values, Changes(row.Issue, project), Fix(row.Issue))).ToList(),
            table.CommonHint);
    }

    public RunLinesView Lines(RunLinesRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        var (_, table) = Result(pin, r.StepNo, r.Rule);
        var row = r.Row >= 0 && r.Row < table.Rows.Count ? table.Rows[r.Row] : throw new BridgeException("Stale", "Nie ma takiego wiersza wyniku – odśwież wynik reguły.");
        if (Scope(pin, row) is not { } scope)
            return new RunLinesView("Wiersz nie wskazuje elementu WBS, cost elementu ani rodzaju kosztu (kolumny ElementWBS, CostElement, RodzajKosztu) – bez linii ACTUALS.", []);
        var lines = data.Lines(scope.Scope, AsOf(pin), pin.AmountField ?? ProjectSettings.DefaultActualsAmount, LineCount);
        var title = $"Linie ACTUALS – {scope.Description}: {lines.Count:#,0} linii, suma {lines.Sum:#,0.00}"
                    + (lines.Count > lines.Rows.Count ? $"; pokazano {lines.Rows.Count} największych (wszystkie – do Excela)" : "")
                    + (scope.Scope.WbsElement is null ? "; linie z elementem WBS programu (bez sieci i zleceń)" : "");
        return new RunLinesView(title, lines.Rows.Select(l => new RunLineView(l.WbsElement, l.CostElement,
            l.FiscalYear is { } year && l.Period is { } period ? $"{year}/{period:00}" : "", l.CreatedOn, l.CostElementName, l.CoObjectName, l.PartnerObject,
            l.PurchaseOrderNumber, l.InvoiceNumber, l.OriginalOrderNumber, l.Quantity, l.Amount, l.FileName, l.RowNumber)).ToList());
    }

    public RunExportResult Export(RunExportRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        var (result, table) = Result(pin, r.StepNo, r.Rule);
        if (saveExcel is null)
            throw new BridgeException("Unavailable", "Zapis do Excela niedostępny.");
        var row = r.Row is { } index && index >= 0 && index < table.Rows.Count ? table.Rows[index] : null;
        var path = saveExcel("Wynik reguły do Excela", $"{project}_{string.Concat(result.Name.Select(c => char.IsLetterOrDigit(c) ? c : '_'))}.xlsx");
        if (path is null)
            return new RunExportResult(false, "Anulowano zapis.");
        var rule = data.Rules().FirstOrDefault(x => string.Equals(x.Name, result.Name, StringComparison.OrdinalIgnoreCase));
        var (context, used) = Context(rule);
        var scope = row is null ? null : Scope(pin, row);
        var lines = scope is null ? null : data.Lines(scope.Value.Scope, AsOf(pin), pin.AmountField ?? ProjectSettings.DefaultActualsAmount, ExportLines);
        var linesTitle = scope is { } s && lines is not null ? $"Linie ACTUALS – {s.Description}: {lines.Count:#,0} linii, suma {lines.Sum:#,0.00}" : "";
        var sheets = new List<(string, IReadOnlyList<string>, IEnumerable<IReadOnlyList<object?>>)>
        {
            ("Wynik", ["Nr", "Poziom", "Problem", "Wskazówka", .. table.Columns],
                table.Rows.Select((x, i) => (IReadOnlyList<object?>)[i + 1, x.LevelText, x.Problem, x.Hint, .. x.Values])),
        };
        if (lines is not null)
            sheets.Add(("Linie ACTUALS", ["Element WBS", "Cost element", "Rok", "Okres", "Created on", "Opis cost elementu", "Opis", "Partner", "Zamówienie", "Faktura",
                    "Zlecenie", "Ilość", "Kwota", "Plik", "Wiersz"],
                lines.Rows.Select(l => (IReadOnlyList<object?>)[l.WbsElement, l.CostElement, l.FiscalYear, l.Period, l.CreatedOn, l.CostElementName, l.CoObjectName,
                    l.PartnerObject, l.PurchaseOrderNumber, l.InvoiceNumber, l.OriginalOrderNumber, l.Quantity, l.Amount, l.FileName, l.RowNumber])));
        sheets.Add(("Opis", ["Opis"], new List<IReadOnlyList<object?>> { new object?[] { $"{project} – {result.Name}" }, new object?[] { data.Scope(pin) },
            new object?[] { context }, new object?[] { used }, new object?[] { linesTitle } }));
        ExcelTableWriter.WriteSheets(path, sheets);
        return new RunExportResult(true, $"Zapisano {Path.GetFileName(path)}.", path);
    }

    public async Task<RunReopenResult> Reopen(RunReopenRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        var comment = r.Comment?.Trim() ?? "";
        if (!pin.IsFrozenPin)
            throw new BridgeException("Refused", "To uruchomienie nie jest zamrożonym zamknięciem okresu.");
        if (comment.Length == 0)
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Podaj komentarz – dlaczego otwierasz zamknięcie okresu.");
        if (data.IsRunning(project))
            throw new BridgeException("Refused", "Przebieg programu trwa – poczekaj na zakończenie.");
        var refused = await data.Reopen(project, pin.PinId, comment);
        return new RunReopenResult(refused is null, refused ?? $"Otwieranie zamknięcia okresu {pin.Period} ({pin.Code} #{pin.PinNo}).");
    }

    public RunCamView Cam(RunCamRequest r, string? message)
    {
        var (project, pin, step, review, editable) = CamStep(r);
        var cycle = data.CamCycle(pin);
        var state = review.Program(project, review.CycleOf(cycle));
        message ??= state.Overdue(DateOnly.FromDateTime(DateTime.Today)) && state.Approved < state.Required
            ? $"Termin cyklu {state.Cycle.Deadline:yyyy-MM-dd} minął – brakujące estymacje można zaakceptować z komentarzem (ETC tych WP jak dotąd)." : "";
        var items = state.Items
            .OrderBy(i => i.Status switch { CamStatuses.Sent => 0, CamStatuses.Returned => 1, CamStatuses.ToDo => 2, CamStatuses.Draft => 3, _ => 4 })
            .ThenBy(i => i.Wp, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Cam, StringComparer.OrdinalIgnoreCase)
            .Select(i =>
            {
                var todo = i.Status == CamStatuses.ToDo;
                return new RunCamItem(i.Wp, i.Name, i.Cam, i.Required, i.Status,
                    i.Status switch { CamStatuses.Approved => "ok", CamStatuses.Sent => "info", CamStatuses.Returned => "crit", _ => "warn" },
                    todo ? null : i.EtcHours, todo ? null : i.Material, i.Currency, i.ForecastFinish?.ToString("yyyy-MM-dd"),
                    i.SubmittedAt is { } s ? $"{s.LocalDateTime:yyyy-MM-dd HH:mm} · {i.SubmittedBy}" : "",
                    i.ReviewedAt is { } rv && i.Status is CamStatuses.Approved or CamStatuses.Returned ? $"{rv.LocalDateTime:yyyy-MM-dd HH:mm} · {i.ReviewedBy}" : "",
                    i.Status == CamStatuses.Returned ? $"uwaga: {i.ReviewNote}" : i.Justification ?? "", i.Version, i.Part,
                    todo ? null : i.Other, todo ? null : i.MaterialOverhead);
            }).ToList();
        return new RunCamView(cycle, state.Summary, editable, state.Required, state.Approved, state.Sent, state.AtCam, state.Missing, message, items,
            step.Notify ? Notifications(review, project, cycle, CanAct(project, pin), null) : null);
    }

    private RunCamView CamDecision(RunCamDecisionRequest r)
    {
        var request = new RunCamRequest(r.Project, r.PinId, r.StepNo);
        var (project, pin, _, review, editable) = CamStep(request);
        if (!editable)
            throw new BridgeException("Refused", "Decyzje o estymacjach – w ostatnim uruchomieniu, gdy etap „Zatwierdzenie ETC” czeka na akceptację.");
        var item = CamItem(project, pin, review, r.Wp, r.Cam);
        if (item.Version != r.Version)
            throw new BridgeException("Stale", $"Estymacja WP {r.Wp} zmieniła się od wczytania – odśwież listę.");
        var decision = r.Decision switch
        {
            "approve" when item.Status == CamStatuses.Sent => review.Approve(item),
            "return" when item.Status == CamStatuses.Sent => review.Return(item, r.Note ?? ""),
            "reopen" when item.Status == CamStatuses.Approved => review.Reopen(item, r.Note ?? ""),
            "correct" when item.Status is CamStatuses.Sent or CamStatuses.Approved => review.Correct(item, Lines(r.Lines), r.Note ?? ""),
            "approve" or "return" or "reopen" or "correct" => throw new BridgeException("Refused", $"Estymacja WP {r.Wp} ma status „{item.Status}” – tej decyzji nie można podjąć."),
            _ => throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznana decyzja '{r.Decision}'"),
        };
        Logger.Information("Decyzja {Decision} o estymacji WP {Wp} programu {Project}: {Ok}", r.Decision, r.Wp, project, decision.Ok);
        return Cam(request, decision.Message);
    }

    /// <summary>Szczegóły estymacji części WP (wiersze lat, historia) – podgląd w każdym uruchomieniu; poprawa – gdy decyzje możliwe.</summary>
    public RunCamDetailView CamDetail(RunCamDetailRequest r)
    {
        var (project, pin, _, review, editable) = CamStep(new RunCamRequest(r.Project, r.PinId, r.StepNo));
        var item = CamItem(project, pin, review, r.Wp, r.Cam);
        var detail = review.Detail(item);
        static string Label(char kind) => kind switch
        {
            CamParts.Hours => "Godziny ETC", CamParts.Materials => "Materiały", CamParts.MaterialOverhead => "Narzut materiałowy", _ => "Inne koszty",
        };
        static string Date(DateOnly? d) => d?.ToString("yyyy-MM-dd") ?? "–";
        return new RunCamDetailView(item.Wp, item.Name, item.Cam, item.Part, item.Status, item.Currency,
            [.. (detail?.Lines ?? []).Select(l => new RunCamLine(l.Kind.ToString(), Label(l.Kind), l.Year, l.Proposal, l.Value))],
            detail is null ? "" : $"{Date(detail.ForecastStart)} – {Date(detail.ForecastFinish)}", detail?.Justification ?? "",
            [.. (detail?.History ?? []).Select(h => new RunCamEvent($"{h.At.LocalDateTime:yyyy-MM-dd HH:mm}", h.By, h.Status, h.Summary, h.Comment ?? ""))],
            editable && detail is not null && item.Status is CamStatuses.Sent or CamStatuses.Approved, item.Version);
    }

    /// <summary>
    /// Nowa runda estymacji (Zatwierdzenie ETC, gdy decyzje możliwe): wysłane i zatwierdzone estymacje programu w cyklu wracają do CAM-ów
    /// z komentarzem, potem e-mail do CAM-ów z zaległościami (ponownie, także powiadomionych w cyklu).
    /// </summary>
    private RunCamView CamNewRound(RunCamRoundRequest r)
    {
        var request = new RunCamRequest(r.Project, r.PinId, r.StepNo);
        var (project, pin, _, review, editable) = CamStep(request);
        if (!editable)
            throw new BridgeException("Refused", "Nowa runda – w ostatnim uruchomieniu, gdy etap „Zatwierdzenie ETC” czeka na akceptację.");
        var comment = r.Comment?.Trim() ?? "";
        if (comment.Length < MinComment)
            throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Podaj komentarz dla CAM-ów – po co nowa runda (min. {MinComment} znaków).");
        var cycle = review.CycleOf(data.CamCycle(pin));
        var round = review.NewRound(project, cycle, comment);
        var notified = review.Notify(project, cycle, pin.PinId, resend: true);
        var sent = notified.Notifications.Count(n => n.Result == CamNotificationResults.Sent);
        Logger.Information("Nowa runda estymacji programu {Project} (cykl {Cycle}): {Message}", project, cycle.Period, round.Message);
        return Cam(request, $"{round.Message} Powiadomienia e-mail: wysłane {sent} z {notified.Notifications.Count}.");
    }

    private static IReadOnlyList<CamReviewLine> Lines(IReadOnlyList<RunCamLineEdit>? lines) =>
        [.. (lines ?? []).Select(l => l.Kind is { Length: 1 } kind && CamParts.All.Contains(kind[0])
            ? new CamReviewLine(kind[0], l.Year, null, l.Value)
            : throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznany rodzaj kosztu '{l.Kind}'"))];

    /// <summary>Pozycja estymacji programu w cyklu uruchomienia – część WP CAM-a (cam null – jedyna część WP).</summary>
    private CamReviewItem CamItem(string project, RunPinRow pin, ICamReview review, string wp, string? cam) =>
        review.Program(project, review.CycleOf(data.CamCycle(pin))).Items
            .FirstOrDefault(i => cam is null ? string.Equals(i.Wp, wp, StringComparison.OrdinalIgnoreCase) : i.Is(wp, cam))
        ?? throw new BridgeException("NotFound", $"Nie ma estymacji WP {wp}{(cam is null ? "" : $" (CAM {cam})")} w tym cyklu.");

    private RunCamView CamResend(RunCamRequest r)
    {
        var (project, pin, step, review, _) = CamStep(r);
        if (!step.Notify)
            throw new BridgeException("Refused", "Ten etap nie powiadamia CAM-ów.");
        if (!CanAct(project, pin))
            throw new BridgeException("Refused", "Ponowna wysyłka – w ostatnim, niezamrożonym uruchomieniu, gdy przebieg nie trwa.");
        var cycle = data.CamCycle(pin);
        var result = review.Notify(project, review.CycleOf(cycle), pin.PinId, resend: true);
        var message = result.Notifications.Count == 0 ? "Brak CAM-ów z zaległymi estymacjami – nic nie wysłano."
            : $"Wysłano ponownie: {result.Notifications.Count(n => n.Result == CamNotificationResults.Sent)} z {result.Notifications.Count}.";
        return Cam(r, null) with { Notify = Notifications(review, project, cycle, true, message) };
    }

    private static RunCamNotifyView Notifications(ICamReview review, string project, string cycle, bool canResend, string? message)
    {
        var rows = review.Notifications(project, cycle).Select(n => new RunCamNotification($"{n.SentAt.LocalDateTime:yyyy-MM-dd HH:mm} · {n.SentBy}", n.Name, n.Email ?? "—",
            n.Result, n.Result == CamNotificationResults.Sent ? "ok" : "warn", n.Wps, n.Message ?? "")).ToList();
        return new RunCamNotifyView($"Powiadomienia CAM – cykl {cycle}", canResend, rows, message ?? (rows.Count == 0 ? "Brak powiadomień w tym cyklu." : ""));
    }

    /// <summary>
    /// Etap „Uruchomienie ETC” albo „Zatwierdzenie ETC” uruchomienia programu; decyzje – tylko Zatwierdzenie ETC: ostatnie, niezamrożone
    /// uruchomienie, etap czeka na akceptację.
    /// </summary>
    private (string Project, RunPinRow Pin, RunStepDefinition Step, ICamReview Review, bool Editable) CamStep(RunCamRequest r)
    {
        var project = Code(r.Project);
        var pin = Owned(project, r.PinId);
        var row = data.Steps(pin.PinId).FirstOrDefault(s => s.StepNo == r.StepNo) ?? throw new BridgeException("NotFound", $"Nie ma etapu {r.StepNo} w tym uruchomieniu.");
        if (!RunActions.HasCondition(row.Action))
            throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Etap {r.StepNo} nie jest etapem „Uruchomienie ETC” ani „Zatwierdzenie ETC”.");
        var review = data.Cams() ?? throw new BridgeException("Unavailable", "Estymacje CAM niedostępne – moduł CAM nie jest uruchomiony.");
        var step = (data.Definition(pin.PinId) ?? RunDefinitions.BuiltIn).Steps.FirstOrDefault(s => s.No == r.StepNo)
                   ?? new RunStepDefinition(row.StepNo, row.Name, row.Action, "", true, []);
        // Decyzje (zatwierdź / zwróć / otwórz) – tylko w Zatwierdzeniu ETC; Uruchomienie ETC – podgląd estymacji i powiadomienia.
        return (project, pin, step, review, row.Action == RunActions.ApproveEtc && CanAct(project, pin) && row.Status == RunStepStatuses.NeedsAction);
    }

    /// <summary>Akcje: ostatnie uruchomienie programu, niezamrożone, przebieg nie trwa.</summary>
    private bool CanAct(string project, RunPinRow pin) =>
        data.Pins(project, 1) is [var latest] && latest.PinId == pin.PinId && !pin.IsFrozen && !data.IsRunning(project);

    private IEnumerable<RunIssueRow> StepIssues(RunPinRow pin, int? stepNo)
    {
        var issues = data.Issues(pin.PinId);
        return stepNo is { } no && data.Steps(pin.PinId).Count > 0 ? issues.Where(i => i.StepNo == no) : issues;
    }

    private (RunRuleResultView Result, RunResultTable Table) Result(RunPinRow pin, int? stepNo, string rule)
    {
        var result = RunOverview.RuleResults(StepIssues(pin, stepNo)).FirstOrDefault(x => x.Name == rule)
                     ?? throw new BridgeException("Stale", $"Nie ma wyników reguły „{rule}” w tym etapie – odśwież wyniki.");
        return (result, RunOverview.ResultTable(result.Issues));
    }

    /// <summary>Co sprawdza reguła i na jakich danych (biblioteka reguł walidacji); kontrola etapu – opis ogólny.</summary>
    private static (string Context, string Data) Context(RunRule? rule) =>
        rule is null ? ("Kontrola etapu przebiegu (import, przypięcie stanu) albo reguła usunięta z reguł walidacji.", "")
            : (rule.Description ?? "(reguła bez opisu)",
                "Dane: " + (RunRules.TablesUsed(rule.Sql) is { Count: > 0 } tables
                    ? string.Join("; ", tables.Select(t => $"{t} – {RunRules.Tables.First(x => x.Name == t).Description}"))
                    : "–"));

    private (RunActualsScope Scope, string Description)? Scope(RunPinRow pin, RunResultRow row) =>
        RunOverview.ActualsScope(row.Issue, kind => data.CostElementsOfKind(pin, kind));

    // Stan plików ACTUALS jak w przypięciu uruchomienia: koniec etapu Przypięcie stanu, a bez niego – koniec uruchomienia albo teraz.
    private DateTimeOffset AsOf(RunPinRow pin) =>
        data.Steps(pin.PinId).FirstOrDefault(s => s.Action == RunActions.Pin)?.FinishedAt ?? pin.FinishedAt ?? DateTimeOffset.Now;

    private static RunIssueItem Item(RunIssueRow issue, string project) =>
        new(issue.Id, RunOverview.LevelText(issue), issue.CheckName, issue.Element, issue.Message, issue.Amount, Changes(issue, project), Fix(issue));

    private static RunChangesLink? Changes(RunIssueRow issue, string project) =>
        RunOverview.ChangesFor(issue, project) is { } c ? new RunChangesLink(c.Kind, c.WbsElements, c.CostElement, c.PinId, c.Scope) : null;

    private static RunFixLink? Fix(RunIssueRow issue) => RunOverview.FixFor(issue) is { } f ? new RunFixLink(f.Dictionary, f.Filter) : null;

    private static string Level(CheckLevel level, bool info) => level switch
    {
        CheckLevel.Error => "error",
        CheckLevel.Warning => "warning",
        _ => info ? "info" : "ok",
    };

    /// <summary>Uruchomienie programu (IDOR: uruchomienie innego programu – NotFound).</summary>
    private RunPinRow Owned(string project, long pinId) =>
        data.Pin(pinId) is { } pin && string.Equals(pin.Project, project, StringComparison.OrdinalIgnoreCase)
            ? pin : throw new BridgeException("NotFound", "Nie ma takiego uruchomienia przebiegu programu.");

    private static string Code(string? project) =>
        string.IsNullOrWhiteSpace(project) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : project.Trim();
}
