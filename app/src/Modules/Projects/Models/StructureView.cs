using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models.Dictionaries;

namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Tabela struktury programu dla ekranu webowego (Projects.GetStructure): wiersze (nakładka z rozwinięciem P1S), kolumny i ich grupy,
/// listy wyboru (CAM – osoby, Cost Category, MPK), węzły nakładki (zmiany drzewa), waluta, błąd kosztów, podsumowanie,
/// nowe elementy PSP z ACTUALS pasujące do węzłów (Candidates).
/// </summary>
public sealed record StructureView(
    IReadOnlyList<StructureGridRow> Rows,
    IReadOnlyList<StructureColumnView> Columns,
    IReadOnlyList<StructureColumns.Group> Groups,
    IReadOnlyDictionary<string, IReadOnlyList<LookupOption>> Lookups,
    IReadOnlyList<PoNode> Nodes,
    string? Currency,
    string? CostsError,
    string MappingInfo,
    StructureSummary Summary,
    DateTimeOffset ReadAt,
    IReadOnlyList<NewElementCandidate> Candidates);
