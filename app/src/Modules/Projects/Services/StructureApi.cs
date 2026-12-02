using System.Collections.Concurrent;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Metody mostka tabeli struktury na ekranie webowym programu (zakładka Struktura) – te same dane, reguły edycji
/// (StructureEdits.CanEdit) i zapis (ProjectService.SaveStructureEdits – „WP i CAM”, „Harmonogram i budżet”, nazwa
/// i Legacy WBS nakładki) co tabela WPF. Komórki zapisują się od razu; zmiany drzewa (przenoszenie, grupy, węzły wirtualne)
/// – ObjectivesApi (Projects.SaveObjectives). Sesja struktury programu w pamięci (koszty, produkcja) – jak ekran WPF.
/// </summary>
public sealed class StructureApi(ProjectService service)
{
    private readonly ConcurrentDictionary<string, StructureSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rodzaj edycji kolumny (null – tylko do odczytu).</summary>
    public static string? Editor(string column) => column switch
    {
        StructureEdits.Name or StructureEdits.P1s => "text",
        StructureEdits.Wp => "check",
        StructureEdits.Cam => "cam",
        StructureEdits.CostCategory => "category",
        StructureEdits.Mpk => "mpk",
        StructureEdits.Start or StructureEdits.Finish or StructureEdits.ActualStart or StructureEdits.ActualFinish
            or StructureEdits.ForecastStart or StructureEdits.ForecastFinish => "date",
        StructureEdits.BacHours or StructureEdits.BacMaterial or StructureEdits.Bac or StructureEdits.EtcHours or StructureEdits.MaterialEtc => "number",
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
            var session = _sessions.GetOrAdd(code, c => new StructureSession(service, c));
            session.Refresh(refreshData: request.Refresh || session.Structure is null);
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
            session.Mapping.Describe, structure.Summary, DateTimeOffset.Now);
    }

    private static string Code(string? code) =>
        string.IsNullOrWhiteSpace(code) ? throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu") : code.Trim();
}
