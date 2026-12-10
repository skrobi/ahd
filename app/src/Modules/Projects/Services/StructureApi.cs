using System.Collections.Concurrent;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka tabeli struktury na ekranie webowym programu (zakładka Struktura) – te same dane, reguły edycji
/// (StructureEdits.CanEdit) i zapis (ProjectService.SaveStructureEdits – „WP i CAM”, „Harmonogram i budżet”, nazwa
/// i Legacy WBS nakładki) co tabela WPF. Komórki zapisują się od razu; zmiany drzewa (przenoszenie, grupy, węzły wirtualne)
/// – ObjectivesApi (Projects.SaveObjectives). Sesja struktury programu w pamięci (koszty, produkcja) – wspólna z przeglądem programu (Session)
/// i z modułem CAM (sessions – słownik sesji modułu Projekty, CamWorkPackagesSource).
/// </summary>
public sealed class StructureApi(ProjectService service, StructureUi? ui = null, ConcurrentDictionary<string, StructureSession>? sessions = null)
{
    private readonly ConcurrentDictionary<string, StructureSession> _sessions = sessions ?? new(StringComparer.OrdinalIgnoreCase);
    // Odczytane pliki struktury czekające na potwierdzenie (Projects.ReadStructureFile → ApplyStructureFile).
    private readonly ConcurrentDictionary<string, (string Code, StructureImportResult File)> _files = new();

    /// <summary>Rodzaj edycji kolumny (null – tylko do odczytu).</summary>
    public static string? Editor(string column) => column switch
    {
        StructureEdits.Name or StructureEdits.P1s => "text",
        StructureEdits.Wp => "check",
        StructureEdits.Cam or StructureEdits.CamHours or StructureEdits.CamMaterials or StructureEdits.CamMaterialOverhead
            or StructureEdits.CamOther => "cam",
        StructureEdits.CostCategory => "category",
        StructureEdits.Mpk => "mpk",
        StructureEdits.Start or StructureEdits.Finish or StructureEdits.ActualStart or StructureEdits.ActualFinish
            or StructureEdits.ForecastStart or StructureEdits.ForecastFinish => "date",
        StructureEdits.BacHours or StructureEdits.BacMaterial or StructureEdits.Bac or StructureEdits.EtcHours or StructureEdits.MaterialEtc
            or StructureEdits.OtherEtc or StructureEdits.MaterialOverheadEtc => "number",
        // Zadania (Tasks) – edycja tylko w wierszach zadań (wersja robocza drzewa na ekranie, zapis „Zapisz strukturę”).
        StructureColumns.TaskWeight or StructureColumns.TaskPercent => "number",
        _ => null,
    };

    public static IReadOnlyList<StructureColumnView> Columns { get; } = StructureColumns.All
        .Select(c => new StructureColumnView(c.Key, c.Header, c.Group, c.Description, c.Width, c.Mono, c.Right, c.FromView ? null : Editor(c.Key)))
        .ToList();

    public void Register(BridgeRouter router)
    {
        router.Register<StructureRequest, StructureView>("Projects.GetStructure", (request, _) =>
        {
            var code = Code(request.Code);
            var session = Session(code);
            session.Load(request.Refresh);
            return Task.FromResult(View(session));
        });
        router.Register<StructureCellsRequest, StructureCellsResult>("Projects.SaveStructureCells", (request, _) =>
        {
            var code = Code(request.Code);
            if (!_sessions.TryGetValue(code, out var session) || session.Structure is null)
                throw new BridgeException("Stale", "Tabela struktury nie jest wczytana – odśwież ekran.");
            var rows = session.Structure.Rows.ToDictionary(r => r.Id);
            var edits = new List<StructureEdit>();
            var missing = new List<StructureEditResult>();
            foreach (var edit in request.Edits ?? [])
            {
                if (!rows.TryGetValue(edit.RowId, out var row))
                {
                    missing.Add(new StructureEditResult(edit.RowId, false, "Wiersza nie ma już w strukturze – odśwież tabelę."));
                    continue;
                }
                var refused = edit.Changes.Keys.FirstOrDefault(c => !StructureEdits.CanEdit(row, c) && !StructureEdits.CanEditWithNewWp(row, c));
                if (refused is not null)
                {
                    missing.Add(new StructureEditResult(edit.RowId, false, $"Kolumny {refused} nie można zmienić w tym wierszu."));
                    continue;
                }
                edits.Add(new StructureEdit(edit.RowId, row, edit.Changes));
            }
            var results = edits.Count == 0 ? [] : service.SaveStructureEdits(code, session.Mapping, edits);
            // Zmiana Legacy WBS / kodu wydzielenia – dane produkcyjne czytane ponownie (jak ekran WPF).
            var p1s = edits.Any(e => e.Changes.ContainsKey(StructureEdits.P1s));
            session.Refresh(refreshData: false, refreshProduction: p1s);
            return Task.FromResult(new StructureCellsResult([.. missing, .. results], View(session)));
        });
    }

    /// <summary>
    /// Funkcje Excel, import źródeł i „Zmiany ACWP” z ekranu webowego – te same operacje co zakładka Struktura WPF; okna
    /// plików, logowanie do SharePoint i okno „Zmiany ACWP” otwiera C# (StructureUi), ekran dostaje tylko wynik.
    /// </summary>
    public void RegisterFiles(BridgeRouter router)
    {
        router.Register<StructureFileRequest, ProjectActionResult>("Projects.ExportStructure", (request, _) =>
        {
            var session = Loaded(request.Code);
            var code = Code(request.Code);
            var path = Ui.SaveExcel("Pobierz strukturę programu", $"{code}_struktura.xlsx");
            if (path is null)
                return Task.FromResult(new ProjectActionResult(false, "Anulowano – struktura nie została zapisana."));
            var rows = service.ExportStructure(path, code, session.Structure!, session.Persons, session.Mpks);
            return Task.FromResult(new ProjectActionResult(true, $"Zapisano – {rows} wierszy struktury.", path));
        });
        router.Register<StructureFileRequest, StructureFileSummary>("Projects.ReadStructureFile", (request, _) =>
        {
            var session = Loaded(request.Code);
            var code = Code(request.Code);
            var path = Ui.OpenExcel($"Wczytaj strukturę programu {code} z Excela (arkusz „Struktura” pobrany z aplikacji)");
            if (path is null)
                return Task.FromResult(new StructureFileSummary(false, "Anulowano – nic nie wczytano.", null, null, 0, 0, 0, 0, 0, 0, []));
            var file = service.ReadStructureFile(path, code, session.Structure!);
            var name = System.IO.Path.GetFileName(path);
            var problems = file.Issues.OrderBy(i => i.Level == Shared.Models.Pipeline.CheckLevel.Error ? 0 : 1)
                .Select(i => $"{(i.Level == Shared.Models.Pipeline.CheckLevel.Error ? "BŁĄD" : "UWAGA")} {i.Element}: {i.Message}").ToList();
            string? token = null;
            if (file.Edits.Count > 0)
            {
                token = Guid.NewGuid().ToString("N");
                _files[token] = (code, file);
            }
            var budgets = file.Edits.Count(e => e.Changes.Keys.Any(StructureEdits.ScheduleColumns.Contains));
            return Task.FromResult(new StructureFileSummary(true, file.Edits.Count == 0 ? $"{name}: brak zmian względem programu." : $"{name}: zmiany w {file.Edits.Count} wierszach.",
                token, name, file.FileRows, file.Edits.Count, file.Count(StructureEdits.Wp), file.Count(StructureEdits.Cam), file.Count(StructureEdits.CostCategory), budgets, problems));
        });
        router.Register<StructureFileRequest, StructureCellsResult>("Projects.ApplyStructureFile", (request, _) =>
        {
            var session = Loaded(request.Code);
            var code = Code(request.Code);
            if (request.Token is null || !_files.TryRemove(request.Token, out var pending) || !string.Equals(pending.Code, code, StringComparison.OrdinalIgnoreCase))
                throw new BridgeException("Stale", "Wczytany plik wygasł – wczytaj go ponownie.");
            var results = service.SaveStructureEdits(code, session.Mapping, pending.File.Edits);
            session.Refresh(refreshData: false, refreshProduction: true);
            return Task.FromResult(new StructureCellsResult(results, View(session)));
        });
        router.Register<ObjectivesFileRequest, ObjectivesFileResult>("Projects.ReadObjectivesFile", (request, _) =>
        {
            var code = Code(request.Code);
            var replace = request.Mode switch
            {
                "replace" => true,
                "add" => false,
                _ => throw new BridgeException(BridgeErrorCodes.InvalidParams, "Mode: add albo replace"),
            };
            var draft = ObjectivesApi.Tree(request.Nodes);
            var path = Ui.OpenExcel(replace ? $"Wczytaj Performance Objectives programu {code} – eksport struktury WBS z SAP (podmiana)"
                : $"Dołóż elementy do programu {code} – eksport struktury WBS z SAP");
            if (path is null)
                return Task.FromResult(new ObjectivesFileResult(false, "Anulowano – nic nie wczytano.", null, 0));
            var read = service.ReadObjectives(path);
            if (read.HasErrors)
                return Task.FromResult(new ObjectivesFileResult(false, $"Plik {read.FileName} ma błędy (ERROR) – nic nie wczytano: "
                    + string.Join("; ", read.Issues.Where(i => i.Level == Shared.Models.Pipeline.CheckLevel.Error).Take(3).Select(i => i.Message)), null, 0));
            if (replace)
            {
                var replaced = ProjectService.Refresh(draft, read.Tree);
                return Task.FromResult(new ObjectivesFileResult(true, $"Wczytano {read.FileName}: {replaced.Nodes.Count} węzłów (węzły wirtualne i ręczne zmiany nie są przenoszone) – zapisz strukturę.",
                    replaced.Flatten().Select(x => x.Node).ToList(), replaced.Nodes.Count));
            }
            var (tree, added, projects) = ProjectService.AddNew(draft, read.Tree);
            return Task.FromResult(added == 0
                ? new ObjectivesFileResult(false, $"Plik {read.FileName} nie zawiera nowych elementów – struktura bez zmian.", null, 0)
                : new ObjectivesFileResult(true, $"Dołożono {added} elementów{(projects.Count > 0 ? $" (Project definition: {string.Join(", ", projects)})" : "")} – zapisz strukturę.",
                    tree.Flatten().Select(x => x.Node).ToList(), added));
        });
        router.Register<StructureFileRequest, ProjectActionResult>("Projects.ImportSources", async (request, ct) =>
        {
            var code = Code(request.Code);
            if (service.Imports is not { } import)
                return new ProjectActionResult(false, "Import źródeł niedostępny – moduł Import nie jest uruchomiony.");
            var sources = service.ProjectSources(code);
            if (sources.Count == 0)
                return new ProjectActionResult(false, "Program nie ma źródeł danych – dodaj definicje źródeł w słowniku programu „Źródła danych”.");
            if (!await Ui.SignIn(import))
                return new ProjectActionResult(false, "Import nie rozpoczęty – logowanie do SharePoint anulowane.");
            var result = await Task.Run(() => import.Import(sources, null, ct), ct);
            if (_sessions.TryGetValue(code, out var session))
                session.Refresh(refreshData: true, refreshProduction: true);
            var errors = result.Issues.Where(i => i.Level == Shared.Models.Pipeline.CheckLevel.Error).Select(i => i.Message).Take(3).ToList();
            return new ProjectActionResult(result.Errors == 0, $"Import źródeł programu #{result.BatchId}: {result.Summary}" + (errors.Count > 0 ? $" – {string.Join("; ", errors)}" : ""));
        });
        // Estymacje CAM WP wiersza (dwuklik w „Estymacja CAM”): wartości i historia – kto i kiedy wprowadzał.
        router.Register<StructureCamRequest, StructureCamView>("Projects.CamEstimates", (request, _) =>
        {
            var session = Loaded(request.Code);
            var row = session.Structure!.Rows.FirstOrDefault(r => r.Id == request.RowId) ?? throw new BridgeException("Stale", "Wiersza nie ma już w strukturze – odśwież tabelę.");
            if (row.Wp is null)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, "Wiersz nie jest WP – estymacje CAM są przy wierszu WP.");
            var details = service.CamEstimateDetails(session.Code, row.Wp, DateOnly.FromDateTime(DateTime.Today))
                          ?? throw new BridgeException("Unavailable", "Estymacje CAM niedostępne – moduł CAM nie jest uruchomiony.");
            var names = session.Persons.GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.OrdinalIgnoreCase);
            return Task.FromResult(CamView(row, details.Cycle.Period, details.Parts, c => names.GetValueOrDefault(c, c)));
        });
        // Zakres ekranu „Zmiany ACWP” (Acwp.* – moduł Przebiegi) z komórki ACWP wiersza struktury.
        router.Register<AcwpChangesWebRequest, AcwpScopeView>("Projects.AcwpScope", (request, _) =>
        {
            var session = Loaded(request.Code);
            if (service.AcwpChanges is null)
                throw new BridgeException("Unavailable", "„Zmiany ACWP” niedostępne – moduł Przebiegi nie jest uruchomiony.");
            var rows = session.Structure!.Rows;
            var row = rows.FirstOrDefault(r => r.Id == request.RowId) ?? throw new BridgeException("Stale", "Wiersza nie ma już w strukturze – odśwież tabelę.");
            var kind = request.Column switch
            {
                StructureColumns.AcwpLabor => Shared.Utils.Dictionaries.GlobalDictionaries.LaborKind,
                StructureColumns.AcwpMaterial => Shared.Utils.Dictionaries.GlobalDictionaries.MaterialKind,
                StructureColumns.AcwpMaterialOverhead => Shared.Utils.Dictionaries.GlobalDictionaries.MaterialOverheadKind,
                StructureColumns.AcwpOther => Shared.Utils.Dictionaries.GlobalDictionaries.OtherKind,
                StructureColumns.Acwp => null,
                _ => throw new BridgeException(BridgeErrorCodes.InvalidParams, "Kolumna ACWP: Acwp, AcwpLabor, AcwpMaterial, AcwpMaterialOverhead, AcwpOther"),
            };
            var elements = WbsElementsOf(rows, row);
            return Task.FromResult(new AcwpScopeView(kind, elements.Count == 0 ? null : elements.ToList(), row.Name));
        });
    }

    /// <summary>Sesja struktury programu – wspólna dla zakładki Struktura i przeglądu programu (ProjectOverviewService).</summary>
    public StructureSession Session(string code) => _sessions.GetOrAdd(code, c => new StructureSession(service, c));

    /// <summary>Zakończony przebieg programu – sesja (jeśli jest) czyta koszty i produkcję przy następnym odczycie.</summary>
    public void Stale(string code)
    {
        if (_sessions.TryGetValue(code, out var session))
            session.MarkStale();
    }

    private StructureUi Ui => ui ?? throw new BridgeException("Unavailable", "Operacja niedostępna na tym ekranie.");

    /// <summary>Widok estymacji WP: każda część z wartościami lat (kolejność: godziny, materiały, narzut, inne koszty) i historią.</summary>
    public static StructureCamView CamView(StructureRow row, string cycle, IReadOnlyList<(Shared.Utils.Data.CamReviewItem Item, Shared.Utils.Data.CamReviewDetail? Detail)> parts,
        Func<string, string> name)
    {
        static string Label(char kind) => kind switch
        {
            Shared.Utils.Data.CamParts.Hours => "Godziny ETC", Shared.Utils.Data.CamParts.Materials => "Materiały",
            Shared.Utils.Data.CamParts.MaterialOverhead => "Narzut materiałowy", _ => "Inne koszty",
        };
        static int Order(char kind) => kind switch { 'H' => 0, 'M' => 1, 'V' => 2, _ => 3 };
        static string At(DateTimeOffset? at, string? by) => at is { } a ? $"{a.LocalDateTime:yyyy-MM-dd HH:mm} · {by}" : "";
        return new StructureCamView(row.Wp!, row.Name, cycle, row.CamEstimate ?? "", row.CamEntered,
            [.. parts.Select(p => new StructureCamPart(name(p.Item.Cam), p.Item.Part, p.Item.Status, p.Item.Currency,
                [.. (p.Detail?.Lines ?? []).OrderBy(l => Order(l.Kind)).ThenBy(l => l.Year).Select(l => new StructureCamLine(Label(l.Kind), l.Year, l.Value))],
                p.Item.ForecastFinish?.ToString("yyyy-MM-dd") ?? "",
                At(p.Item.SubmittedAt, p.Item.SubmittedBy), At(p.Item.ReviewedAt, p.Item.ReviewedBy), p.Item.ReviewNote ?? p.Item.Justification ?? "",
                [.. (p.Detail?.History ?? []).Select(h => new StructureCamEvent($"{h.At.LocalDateTime:yyyy-MM-dd HH:mm}", h.By, h.Status, h.Summary, h.Comment ?? ""))]))]);
    }

    private StructureSession Loaded(string? code) =>
        _sessions.TryGetValue(Code(code), out var session) && session.Structure is not null
            ? session : throw new BridgeException("Stale", "Tabela struktury nie jest wczytana – odśwież ekran.");

    /// <summary>Elementy CES wiersza i jego poddrzewa – zakres okna „Zmiany ACWP”.</summary>
    public static IReadOnlyList<string> WbsElementsOf(IReadOnlyList<StructureRow> rows, StructureRow row)
    {
        var children = rows.Where(r => r.ParentId is not null).ToLookup(r => r.ParentId!);
        var result = new List<string>();
        var stack = new Stack<StructureRow>([row]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current.WbsElement is { Length: > 0 } wbs)
                result.Add(wbs);
            foreach (var child in children[current.Id])
                stack.Push(child);
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Wiersze wczytanej tabeli struktury programu (kontrola dat zadań); tabela niewczytana – null.</summary>
    public IReadOnlyList<StructureRow>? LoadedRows(string code) =>
        _sessions.TryGetValue(code, out var session) ? session.Structure?.Rows : null;

    /// <summary>Po zapisie nakładki (ObjectivesApi) – przebudowa struktury przy następnym odczycie z bieżącej nakładki.</summary>
    public void Invalidate(string code)
    {
        if (_sessions.TryGetValue(code, out var session))
            session.Refresh(refreshData: false, refreshProduction: true);
    }

    private static StructureView View(StructureSession session)
    {
        var structure = session.Structure!;
        var editable = StructureColumns.All.Where(c => !c.FromView && Editor(c.Key) is not null).Select(c => c.Key).ToList();
        var rows = structure.Rows
            .Select(r => new StructureGridRow(r, editable.Where(c => StructureEdits.CanEdit(r, c) || StructureEdits.CanEditWithNewWp(r, c)).ToList()))
            .ToList();
        var lookups = new Dictionary<string, IReadOnlyList<Shared.Models.Dictionaries.LookupOption>>
        {
            ["cam"] = session.Persons,
            ["category"] = session.Categories,
            ["mpk"] = session.Mpks,
        };
        var costs = session.Costs;
        return new StructureView(rows, Columns, StructureColumns.Groups, lookups, session.Tree.Flatten().Select(x => x.Node).ToList(), costs.Currency, costs.Error,
            session.Mapping.Describe, structure.Summary, DateTimeOffset.Now, Candidates(session.Tree, costs.NewElements));
    }

    /// <summary>
    /// Nowe elementy PSP (migracja 063): elementy CES z ACTUALS spoza struktury o tym samym Project definition co elementy
    /// programu – nie liczą się do kosztów, do decyzji analityka. Miejsce propozycji: element nakładki, pod którego kodem
    /// leży (kod węzła + kropka – najdłuższy pasujący); bez niego – węzeł z elementem = Project definition, a bez niego obok
    /// najpłytszego elementu z tym Project definition (pod jego rodzicem; element najwyższego poziomu – pod nim).
    /// </summary>
    public static IReadOnlyList<NewElementCandidate> Candidates(PoTree tree, NewElementsData data)
    {
        var flat = tree.Flatten();
        var known = tree.Nodes.Select(n => n.WbsElement).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var anchors = flat.Where(x => !x.Node.IsVirtual && !string.IsNullOrWhiteSpace(x.Node.WbsElement)).ToList();
        PoNode? ByCode(string element) =>
            anchors.Where(x => element.StartsWith(x.Node.WbsElement + ".", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Node.WbsElement!.Length).Select(x => x.Node).FirstOrDefault();
        PoNode? ByDefinition(string? definition)
        {
            if (string.IsNullOrWhiteSpace(definition))
                return null;
            if (anchors.Where(x => string.Equals(x.Node.WbsElement, definition, StringComparison.OrdinalIgnoreCase)).Select(x => x.Node).FirstOrDefault() is { } own)
                return own;
            var siblings = data.Known.Where(k => string.Equals(k.ProjectDefinition, definition, StringComparison.OrdinalIgnoreCase))
                .Select(k => k.WbsElement).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var sibling = anchors.Where(x => siblings.Contains(x.Node.WbsElement!)).OrderBy(x => x.Depth).Select(x => x.Node).FirstOrDefault();
            return sibling?.ParentKey is { } parent ? tree.Nodes.FirstOrDefault(n => n.Key == parent) ?? sibling : sibling;
        }
        return data.Rows
            .Where(r => !string.IsNullOrWhiteSpace(r.WbsElement) && !known.Contains(r.WbsElement))
            .GroupBy(r => r.WbsElement, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Element: g.Key, Parent: ByCode(g.Key) ?? ByDefinition(g.First().ProjectDefinition), Amount: g.Sum(r => r.Amount), Hours: g.Sum(r => r.Hours),
                Name: g.Select(r => r.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))))
            .Where(x => x.Parent is not null)
            .OrderBy(x => x.Element, StringComparer.OrdinalIgnoreCase)
            .Select(x => new NewElementCandidate(x.Element, x.Parent!.Key, x.Parent.Name, x.Amount, x.Hours, x.Name))
            .ToList();
    }

    private static string Code(string? code) =>
        string.IsNullOrWhiteSpace(code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : code.Trim();
}
