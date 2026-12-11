using PzlEv.Modules.Projects.Models;
using PzlEv.Modules.Projects.Services;
using PzlEv.Shared.Models.Pipeline;
using Xunit;

namespace PzlEv.Tests.Projects;

/// <summary>Zadania (Tasks) pod węzłami struktury (docs/performance-objectives.md, rozdz. 4.2b): % Complete rodzica, status, kontrola przed zapisem.</summary>
public class StructureTasksTests
{
    private static StructureTask Task(long key, decimal weight, decimal percent, long? parent = 1, string? p1s = null, string? name = null) =>
        new() { Key = key, ParentKey = p1s is null ? parent : null, ParentP1s = p1s, Name = name ?? $"Z{key}", Weight = weight, PercentComplete = percent };

    private static PoTree Tree()
    {
        var tree = new PoTree();
        tree.Add(new PoNode { Key = 1, NodeId = 1, Version = 1, IsVirtual = true, Name = "Kabina" });
        tree.Add(new PoNode { Key = 2, NodeId = 2, Version = 1, ParentKey = 1, WbsElement = "4D06WP000001", Name = "Podłoga", LegacyWbs = "AC-1" });
        return tree;
    }

    private static StructureRow Row(string id, string? parentId, GridRowKind kind, string name, long? nodeKey = null, string? p1s = null, string? wp = null,
        string? start = null, string? finish = null, string? inheritedWp = null) =>
        new(id, parentId, 0, kind, nodeKey, false, name, null, p1s, null, false, wp, null, null, [], 0, 0, start, finish, null, false, InheritedWp: inheritedWp);

    [Fact]
    public void Parent_percent_is_weighted_sum_of_tasks()
    {
        Assert.Equal(70m, StructureTasks.ParentPercent([Task(1, 60, 50), Task(2, 40, 100)]));
        Assert.Equal(100m, StructureTasks.ParentPercent([Task(1, 25, 100), Task(2, 75, 100)]));
        Assert.Null(StructureTasks.ParentPercent([]));
    }

    [Theory]
    [InlineData(0, StructureTasks.Planned)]
    [InlineData(0.01, StructureTasks.InProgress)]
    [InlineData(99.99, StructureTasks.InProgress)]
    [InlineData(100, StructureTasks.Completed)]
    public void Status_follows_percent_complete_completed_only_at_100(double percent, string status)
    {
        Assert.Equal(status, StructureTasks.StatusOf((decimal)percent));
        Assert.Equal(status, Task(1, 100, (decimal)percent).Status);
    }

    [Fact]
    public void Weights_under_one_parent_must_sum_to_100()
    {
        Assert.Empty(StructureTasks.Validate([Task(1, 60, 0), Task(2, 40, 0), Task(3, 100, 0, p1s: "AC-1.2")], Tree(), null));

        var issues = StructureTasks.Validate([Task(1, 60, 0), Task(2, 30, 0)], Tree(), null);

        var issue = Assert.Single(issues);
        Assert.Equal(CheckLevel.Error, issue.Level);
        Assert.Equal("Suma wag zadań pod „Kabina” wynosi 90 – musi wynosić 100", issue.Message);
    }

    [Fact]
    public void Weight_percent_name_and_parent_are_checked()
    {
        var issues = StructureTasks.Validate(
            [Task(1, 0, 0), Task(2, 100, 120, parent: 2), Task(3, 100, 0, parent: 99), Task(4, 100, 0, parent: null), Task(5, 100, 0, parent: 2, name: " ")],
            Tree(), null);

        Assert.All(issues, i => Assert.Equal(CheckLevel.Error, i.Level));
        Assert.Contains(issues, i => i.Message.StartsWith("Waga zadania musi być większa od 0") && i.Element == "Z1");
        Assert.Contains(issues, i => i.Message.StartsWith("% Complete zadania musi być w zakresie 0–100") && i.Element == "Z2");
        Assert.Contains(issues, i => i.Message == "Węzeł nadrzędny zadania nie istnieje w strukturze" && i.Element == "Z3");
        Assert.Contains(issues, i => i.Message.Contains("nie może być na najwyższym poziomie") && i.Element == "Z4");
        Assert.Contains(issues, i => i.Message == "Zadanie bez nazwy");
    }

    [Fact]
    public void Dates_outside_parent_range_are_rejected_with_message()
    {
        var rows = new[]
        {
            Row("po:1", null, GridRowKind.Objective, "Kabina", nodeKey: 1),
            Row("po:2", "po:1", GridRowKind.Objective, "Podłoga", nodeKey: 2, p1s: "AC-1", wp: "AC-1", start: "2026-02-01", finish: "2026-06-30"),
            Row("p1s:AC-1.2", "po:2", GridRowKind.P1s, "Panel", p1s: "AC-1.2", inheritedWp: "AC-1"),
        };
        var inside = Task(1, 100, 0, parent: 2);
        inside.BaselineStart = new DateOnly(2026, 2, 1);
        inside.ActualFinish = new DateOnly(2026, 6, 30);
        var outside = Task(2, 100, 0, p1s: "ac-1.2");   // wiersz P1S w WP AC-1 – zakres tego WP
        outside.BaselineStart = new DateOnly(2026, 1, 10);
        var free = Task(3, 100, 0, parent: 1);           // rodzic bez dat – bez ograniczenia
        free.BaselineStart = new DateOnly(2020, 1, 1);

        var issues = StructureTasks.Validate([inside, outside, free], Tree(), rows);

        var issue = Assert.Single(issues);
        Assert.Equal(CheckLevel.Error, issue.Level);
        Assert.Equal("Baseline Start zadania (2026-01-10) poza zakresem dat „AC-1.2” (2026-02-01 – 2026-06-30)", issue.Message);
    }

    [Fact]
    public void Start_after_finish_and_missing_p1s_row()
    {
        var task = Task(1, 100, 0, p1s: "AC-9");
        task.ActualStart = new DateOnly(2026, 5, 1);
        task.ActualFinish = new DateOnly(2026, 4, 1);

        var issues = StructureTasks.Validate([task], Tree(), [Row("po:1", null, GridRowKind.Objective, "Kabina", nodeKey: 1)]);

        Assert.Contains(issues, i => i.Level == CheckLevel.Error && i.Message == "Actual Start zadania jest późniejszy niż Actual Finish");
        Assert.Contains(issues, i => i.Level == CheckLevel.Warning && i.Message.Contains("AC-9"));   // brak wiersza P1S nie blokuje zapisu
    }
    [Fact]
    public void Wp_tasks_are_tasks_under_wp_row_and_rows_inside_it()
    {
        IReadOnlyList<StructureRow> rows =
        [
            Row("po:1", null, GridRowKind.Objective, "Kabina", nodeKey: 1),
            Row("po:2", "po:1", GridRowKind.Objective, "Podłoga", nodeKey: 2, wp: "WP-1"),
            Row("p1s:AC-1", "po:2", GridRowKind.P1s, "AC-1 Belka", p1s: "AC-1", inheritedWp: "WP-1"),
            Row("p1s:AC-9", "po:1", GridRowKind.P1s, "AC-9 Inna", p1s: "AC-9", wp: "WP-2"),
        ];
        StructureTask[] tasks =
        [
            Task(10, 100, 50, p1s: "ac-1"),
            Task(11, 60, 100, parent: 2), Task(12, 40, 0, parent: 2),
            Task(13, 100, 0, parent: 1), Task(14, 100, 0, p1s: "AC-9"), Task(15, 100, 0, p1s: "AC-404"),
        ];
        tasks[2].SortOrder = 1;

        var own = StructureTasks.ForWp(rows, tasks, " wp-1 ");

        // Kolejność wierszy struktury (wiersz WP, potem P1S w jego wnętrzu), w wierszu – SortOrder; bez zadań innych WP, wiersza nad WP i bez wiersza.
        Assert.Equal([11L, 12L, 10L], own.Select(x => x.Task.Key));
        Assert.Equal(["Podłoga", "Podłoga", "AC-1 Belka"], own.Select(x => x.Parent.Name));
    }

    [Fact]
    public void Cam_progress_checks_percent_and_actual_dates_in_parent_range()
    {
        var parent = Row("po:2", null, GridRowKind.Objective, "Podłoga", nodeKey: 2, wp: "WP-1", start: "2026-01-01", finish: "2026-12-31");
        IReadOnlyList<StructureRow> rows = [parent];
        var ok = Task(1, 100, 100, parent: 2);
        ok.ActualFinish = new DateOnly(2026, 6, 1);
        var bad = Task(2, 100, 120, parent: 2, name: "Odbiór");
        bad.ActualStart = new DateOnly(2027, 2, 1);
        bad.ActualFinish = new DateOnly(2027, 1, 1);

        Assert.Empty(StructureTasks.ValidateProgress(rows, [(ok, parent)]));
        var errors = StructureTasks.ValidateProgress(rows, [(bad, parent)]);

        Assert.Equal(4, errors.Count);
        Assert.Contains("Odbiór: % Complete musi być w zakresie 0–100 (jest 120)", errors);
        Assert.Contains("Odbiór: Actual Start jest późniejszy niż Actual Finish", errors);
        Assert.Contains("Odbiór: Actual Finish (2027-01-01) poza zakresem dat „Podłoga” (2026-01-01 – 2026-12-31)", errors);
    }
}
