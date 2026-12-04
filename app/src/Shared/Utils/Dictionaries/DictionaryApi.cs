using System.Collections.Concurrent;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Files;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Shared.Utils.Dictionaries;

/// <summary>
/// Metody mostka tabeli słownika (docs/architektura.md, rozdz. 5.4; docs/slowniki.md, rozdz. 1) – wspólne dla ekranu Słowniki
/// (słowniki globalne) i zakładek „Słowniki programu” / „Konfiguracja” ekranu programu; zakres (IDictionaryScope) wskazuje
/// słowniki i ich reguły. Operacje:
/// <list type="bullet">
/// <item>Dictionaries.List, Dictionaries.Get, Dictionaries.TakeOpen – lista i tabela (komórki jako tekst do edycji, problemy komórek, listy wyboru);</item>
/// <item>Dictionaries.CheckCells – wpis do komórek: opis z listy zamieniony na wartość (np. imię i nazwisko → USRID) i problem
/// komórki (DictionaryCells) – sprawdzenie od razu po wpisaniu, w C# (jedna implementacja reguł);</item>
/// <item>Dictionaries.Save – zapis z walidacją (ERROR blokuje, WARNING – potwierdzenie), konflikt równoczesnej edycji;</item>
/// <item>Dictionaries.History – wersje wiersza; Dictionaries.Export, ReadFile / ApplyFile / DiscardFile – Excel z podglądem różnic.</item>
/// </list>
/// Okna plików otwiera C# (DictionaryUi); podgląd czeka na zatwierdzenie pod tokenem (ekran nie dostaje ścieżek ani wierszy pliku).
/// Zdarzenie Dictionaries.Open – czeka słownik z filtrem do otwarcia (Open, „Popraw w aplikacji”; odbiór – Dictionaries.TakeOpen).
/// </summary>
public sealed class DictionaryApi(IDictionaryScope scope, DictionaryUi? ui = null)
{
    /// <summary>Pierwsze pozycje każdego rodzaju różnic i problemów w podglądzie – duży słownik to tysiące wierszy.</summary>
    public const int PreviewLimit = 200;

    private readonly ConcurrentDictionary<string, (string Dictionary, string? Project, ImportPreview Preview)> _previews = new();
    private readonly ConcurrentDictionary<string, DictionaryTableData> _tables = new();
    private readonly object _openLock = new();
    private DictionaryOpen? _open;
    private BridgeRouter? _router;

    public void Register(BridgeRouter router)
    {
        _router = router;
        router.Register<DictionaryListRequest, IReadOnlyList<DictionaryListItem>>("Dictionaries.List", (request, _) => Task.FromResult(scope.List(request.Project)));
        router.Register("Dictionaries.TakeOpen", _ =>
        {
            lock (_openLock)
            {
                var open = _open;
                _open = null;
                return Task.FromResult(open);
            }
        });
        router.Register<DictionaryRequest, DictionaryTableView>("Dictionaries.Get", (request, _) =>
            Task.FromResult(Table(request.Dictionary, request.Project)));
        router.Register<DictionaryCheckRequest, IReadOnlyList<DictionaryCellResult>>("Dictionaries.CheckCells", (request, _) =>
        {
            var data = _tables.TryGetValue(Key(request.Dictionary, request.Project), out var cached) ? cached : Load(request.Dictionary, request.Project);
            return Task.FromResult(Check(data, request.Cells ?? []));
        });
        router.Register<DictionarySaveRequest, DictionarySaveResult>("Dictionaries.Save", (request, _) =>
        {
            var spec = (_tables.TryGetValue(Key(request.Dictionary, request.Project), out var cached) ? cached : Load(request.Dictionary, request.Project)).Spec;
            var working = Rows(spec, request.Rows);
            var removed = Rows(spec, request.Removed);
            var outcome = scope.Save(request.Dictionary, request.Project, working, removed, request.ConfirmWarnings);
            return Task.FromResult(Result(outcome, request.Dictionary, request.Project, working.Count));
        });
        router.Register<DictionaryHistoryRequest, IReadOnlyList<DictionaryHistoryItem>>("Dictionaries.History", (request, _) =>
        {
            var data = Load(request.Dictionary, request.Project);
            // Tylko wiersze tego słownika (i programu) – identyfikator z ekranu nie otwiera historii innego słownika.
            if (!data.Rows.Any(r => r.Row.RowId == request.RowId))
                throw new BridgeException("Stale", "Wiersza nie ma już w słowniku – odśwież tabelę.");
            return Task.FromResult(History(data, scope.History(request.RowId)));
        });
        router.Register<DictionaryRequest, DictionaryActionResult>("Dictionaries.Export", (request, _) =>
        {
            var (title, fileName) = scope.ExportTarget(request.Dictionary, request.Project);
            var path = Ui.SaveExcel(title, fileName);
            if (path is null)
                return Task.FromResult(new DictionaryActionResult(false, "Anulowano – plik nie został zapisany."));
            try
            {
                return Task.FromResult(new DictionaryActionResult(true, scope.Export(request.Dictionary, request.Project, path), path));
            }
            catch (Exception ex) when (FileInUse.Is(ex))
            {
                return Task.FromResult(new DictionaryActionResult(false, FileInUse.Describe(ex)));
            }
        });
        router.Register<DictionaryRequest, DictionaryPreviewView>("Dictionaries.ReadFile", (request, _) =>
        {
            Load(request.Dictionary, request.Project);   // nieznany słownik albo program – błąd przed oknem pliku
            var path = Ui.OpenExcel(scope.OpenTitle(request.Dictionary, request.Project));
            if (path is null)
                return Task.FromResult(NotRead("Anulowano – nic nie wczytano."));
            ImportPreview preview;
            try
            {
                preview = scope.ReadFile(request.Dictionary, request.Project, path);
            }
            catch (Exception ex) when (FileInUse.Is(ex))
            {
                return Task.FromResult(NotRead(FileInUse.Describe(ex)));
            }
            return Task.FromResult(Preview(request.Dictionary, request.Project, preview, "Plik"));
        });
        router.Register<DictionaryTokenRequest, DictionarySaveResult>("Dictionaries.ApplyFile", (request, _) =>
        {
            if (!_previews.TryRemove(request.Token ?? "", out var pending))
                throw new BridgeException("Stale", "Podgląd wygasł – wczytaj plik ponownie.");
            var outcome = scope.ApplyFile(pending.Dictionary, pending.Project, pending.Preview);
            return Task.FromResult(Result(outcome, pending.Dictionary, pending.Project, pending.Preview.Working.Count));
        });
        router.Register<DictionaryTokenRequest, bool>("Dictionaries.DiscardFile", (request, _) => Task.FromResult(_previews.TryRemove(request.Token ?? "", out var _)));
    }

    /// <summary>
    /// Otwarcie słownika z filtrem („Popraw w aplikacji”): zgłoszenie czeka na odbiór przez ekran (Dictionaries.TakeOpen –
    /// przy starcie ekranu i po zdarzeniu Dictionaries.Open); ekran otwierany pierwszy raz nie odbiera jeszcze zdarzeń.
    /// </summary>
    public void Open(string dictionary, string? filter)
    {
        lock (_openLock)
        {
            _open = new DictionaryOpen(dictionary, filter);
        }
        _router?.Publish("Dictionaries.Open", new { dictionary });
    }

    /// <summary>
    /// Podgląd zastąpienia zawartości słownika (plik, HR, ACTUALS) pod tokenem do zatwierdzenia (Dictionaries.ApplyFile);
    /// source – skąd dane („Plik”, „Dane z HR”) w komunikacie.
    /// </summary>
    public DictionaryPreviewView Preview(string dictionary, string? project, ImportPreview preview, string source, string? message = null)
    {
        string? token = null;
        if (!preview.HasErrors && preview.HasChanges)
        {
            token = Guid.NewGuid().ToString("N");
            _previews[token] = (dictionary, project, preview);
        }
        var lines = new List<string>();
        AddLines(lines, "+", preview.Added);
        AddLines(lines, "~", preview.Changed);
        AddLines(lines, "−", preview.Removed);
        // Najpierw ERROR, potem WARNING; tysiące ostrzeżeń dużego słownika – pierwsze PreviewLimit.
        var issues = preview.Issues.OrderBy(i => i.Level == CheckLevel.Error ? 0 : 1).Take(PreviewLimit).Select(i => IssueView(i, null)).ToList();
        message ??= preview.HasErrors
            ? $"{source} ma błędy (ERROR) – nie można wczytać."
            : preview.HasChanges ? "Sprawdź różnice i zatwierdź wczytanie." : $"{source} nie zawiera zmian względem słownika.";
        return new DictionaryPreviewView(true, message, token, preview.FileName, preview.Added.Count, preview.Changed.Count, preview.Removed.Count,
            lines, issues, preview.Issues.Count, preview.HasErrors, preview.HasChanges);
    }

    /// <summary>Słownik wczytany z zakresu (zapamiętany do sprawdzania komórek i zapisu).</summary>
    public DictionaryTableData Load(string? dictionary, string? project)
    {
        if (string.IsNullOrWhiteSpace(dictionary))
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu słownika");
        var data = scope.Load(dictionary, project);
        _tables[Key(dictionary, project)] = data;
        return data;
    }

    public DictionaryTableView Table(string dictionary, string? project) => View(Load(dictionary, project), project);

    private DictionaryUi Ui => ui ?? throw new BridgeException("Unavailable", "Operacja niedostępna na tym ekranie.");

    private static string Key(string? dictionary, string? project) => $"{project?.Trim().ToUpperInvariant()}\u001f{dictionary}";

    private DictionarySaveResult Result(SaveOutcome outcome, string dictionary, string? project, int rows)
    {
        var table = outcome.Status is SaveStatus.Saved or SaveStatus.NoChanges ? Table(dictionary, project) : null;
        return new DictionarySaveResult(outcome.Status, outcome.Message, outcome.Issues.Select(i => IssueView(i, rows)).ToList(), table);
    }

    private static DictionaryPreviewView NotRead(string message) => new(false, message, null, null, 0, 0, 0, [], [], 0, false, false);

    private static void AddLines(List<string> lines, string sign, IReadOnlyList<string> items)
    {
        lines.AddRange(items.Take(PreviewLimit).Select(i => $"{sign} {i}"));
        if (items.Count > PreviewLimit)
            lines.Add($"{sign} … i {items.Count - PreviewLimit} więcej");
    }

    // ---------- odwzorowanie na kontrakty ekranu (bez stanu – testy) ----------

    /// <summary>Tabela: komórki – ValueFormat.Display, problemy komórek – DictionaryCells.Check.</summary>
    public static DictionaryTableView View(DictionaryTableData data, string? project)
    {
        var spec = data.Spec;
        var options = spec.Columns.Select(c => Options(data, c)).ToList();
        var rows = data.Rows.Select(x =>
        {
            var cells = spec.Columns.Select(c => (string?)ValueFormat.Display(c, x.Row[c.Name])).ToList();
            var problems = spec.Columns.Select((c, i) => (i, Issue: DictionaryCells.Check(spec, c, cells[i], options[i])))
                .Where(p => p.Issue is not null)
                .Select(p => new DictionaryCellProblem(p.i, Level(p.Issue!.Level), p.Issue.Message))
                .ToList();
            return new DictionaryRowView(x.Row.RowId, x.Row.Version, cells, x.Inherited, problems);
        }).ToList();
        // Listy zależne (LookupBy) – także pozycje pod kluczami DictColumn.DependentKey.
        var dependent = spec.Columns.Where(c => c is { Lookup: not null, LookupBy: not null }).Select(c => c.Lookup + "|").ToList();
        var lookups = data.Lookups.Keys
            .Where(code => spec.Columns.Any(c => c.Lookup == code) || dependent.Any(code.StartsWith))
            .ToDictionary(code => code, code => data.Lookups[code]);
        return new DictionaryTableView(spec.Code, project, spec.Name, spec.Description, Columns(spec), rows, lookups, DateTimeOffset.Now);
    }

    public static IReadOnlyList<DictionaryColumnView> Columns(DictionarySpec spec) =>
        spec.Columns.Select(c => new DictionaryColumnView(c.Name, c.Type, c.Key, c.Required || c.Key && !spec.EmptyKeyPartsAllowed, c.Choices, c.Lookup,
            DictionaryService.ColumnNote(spec, c), c.LookupBy)).ToList();

    /// <summary>Wpis do komórek: wartość (DictionaryCells.Resolve) i problem komórki.</summary>
    public static IReadOnlyList<DictionaryCellResult> Check(DictionaryTableData data, IReadOnlyList<DictionaryCellInput> cells)
    {
        var spec = data.Spec;
        return cells.Select(cell =>
        {
            if (cell.Column < 0 || cell.Column >= spec.Columns.Count)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Kolumna {cell.Column} spoza słownika „{spec.Name}”");
            var column = spec.Columns[cell.Column];
            var options = Options(data, column);
            var value = DictionaryCells.Resolve(cell.Text, options);
            var issue = DictionaryCells.Check(spec, column, value, options);
            return new DictionaryCellResult(value, issue is null ? null : Level(issue.Level), issue?.Message);
        }).ToList();
    }

    /// <summary>Wiersze z ekranu → wiersze słownika (wartości po nazwie kolumny); liczba komórek musi odpowiadać kolumnom.</summary>
    public static List<DictRow> Rows(DictionarySpec spec, IReadOnlyList<DictionaryRowInput>? rows) =>
        (rows ?? []).Select(r =>
        {
            if (r.Cells is null || r.Cells.Count != spec.Columns.Count)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Wiersz słownika „{spec.Name}” musi mieć {spec.Columns.Count} komórek");
            return new DictRow(r.RowId, r.Version, spec.Columns.Select((c, i) => (c.Name, Value: ValueFormat.Clean(r.Cells[i])))
                .ToDictionary(x => x.Name, x => x.Value));
        }).ToList();

    /// <summary>Problem walidacji; „wiersz N” (pozycja w zapisanym zestawie) → indeks wiersza żądania.</summary>
    public static DictionaryIssueView IssueView(Issue issue, int? rows)
    {
        int? row = rows is { } count && issue.Element is { } element && element.StartsWith("wiersz ", StringComparison.Ordinal)
            && int.TryParse(element.AsSpan(7), out var n) && n >= 1 && n <= count ? n - 1 : null;
        return new DictionaryIssueView(Level(issue.Level), issue.Message, issue.Element, row);
    }

    /// <summary>Historia wiersza: od najnowszej wersji, wartości kolumn powiązanych – opis.</summary>
    public static IReadOnlyList<DictionaryHistoryItem> History(DictionaryTableData data, IReadOnlyList<DictionaryEntryRow> versions)
    {
        var spec = data.Spec;
        var items = new List<DictionaryHistoryItem>();
        for (var i = versions.Count - 1; i >= 0; i--)
        {
            var v = versions[i];
            var values = string.Join(" · ", spec.Columns.Select(c => $"{c.Name}: {(c.Lookup is not null && Options(data, c) is { } options
                ? DictionaryCells.Display(v.Values.GetValueOrDefault(c.Name), options)
                : ValueFormat.Display(c, v.Values.GetValueOrDefault(c.Name)))}"));
            var note = v.SupersededAt is null
                ? "bieżąca"
                : i == versions.Count - 1
                    ? $"usunięta {v.SupersededAt:yyyy-MM-dd HH:mm} – {v.SupersededBy}"
                    : $"zastąpiona {v.SupersededAt:yyyy-MM-dd HH:mm}";
            items.Add(new DictionaryHistoryItem($"{v.RecordedAt:yyyy-MM-dd HH:mm}", v.RecordedBy, values, note));
        }
        return items;
    }

    private static IReadOnlyList<LookupOption>? Options(DictionaryTableData data, DictColumn column) =>
        column.Lookup is { } code && data.Lookups.TryGetValue(code, out var options) ? options : null;

    private static string Level(CheckLevel level) => level == CheckLevel.Error ? "error" : "warning";
}
