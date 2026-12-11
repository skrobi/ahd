using PzlEv.Modules.Projects.Services;

namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Zadanie (Task) pod węzłem struktury (META_StructureTask; docs/performance-objectives.md, rozdz. 4.2b – wzór: Deltek Cobra
/// Steps / Milestones): dziecko węzła nakładki (ParentKey – klucz węzła w edycji: NodeId albo liczba ujemna nowego węzła) albo
/// wiersza P1S (ParentP1s – kod elementu); dokładnie jeden rodzic. Nie jest WP – bez budżetu, CAM, Cost Category, MPK.
/// Weight – udział w zaawansowaniu rodzica (suma wag pod rodzicem = 100), PercentComplete 0–100. Status wyliczany z % Complete.
/// Key – identyfikator w edycji: TaskId zadania zapisanego, liczba ujemna dla nowego. TaskId / Version – wersja, na której
/// pracuje użytkownik (null – nowe zadanie). Tylko wyświetlanie – bez wpływu na EVM, BCWP i przebieg.
/// </summary>
public sealed class StructureTask
{
    public long Key { get; init; }

    public long? TaskId { get; set; }

    public int? Version { get; set; }

    public long? ParentKey { get; set; }

    public string? ParentP1s { get; set; }

    public int SortOrder { get; set; }

    public string Name { get; set; } = "";

    public decimal Weight { get; set; }

    public decimal PercentComplete { get; set; }

    public DateOnly? BaselineStart { get; set; }

    public DateOnly? BaselineFinish { get; set; }

    public DateOnly? ActualStart { get; set; }

    public DateOnly? ActualFinish { get; set; }

    /// <summary>Planned (0%), InProgress (&gt;0 i &lt;100), Completed (100%).</summary>
    public string Status => StructureTasks.StatusOf(PercentComplete);

    public StructureTask Copy() => (StructureTask)MemberwiseClone();

    /// <summary>Te same dane (bez identyfikatorów i wersji) – czy zapis ma utworzyć nową wersję.</summary>
    public bool SameContent(StructureTask other) =>
        ParentKey == other.ParentKey && string.Equals(ParentP1s, other.ParentP1s, StringComparison.OrdinalIgnoreCase) && SortOrder == other.SortOrder
        && Name == other.Name && Weight == other.Weight && PercentComplete == other.PercentComplete
        && BaselineStart == other.BaselineStart && BaselineFinish == other.BaselineFinish
        && ActualStart == other.ActualStart && ActualFinish == other.ActualFinish;
}
