using System.Globalization;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Zadania (Tasks) pod węzłami struktury (docs/performance-objectives.md, rozdz. 4.2b): status z % Complete, zaawansowanie rodzica
/// z zadań (ważona suma) i kontrola przed „Zapisz strukturę”. Tylko wyświetlanie – nie wchodzi do EVM, BCWP ani przebiegu.
/// Ta sama logika na ekranie: app/web/src/screens/projects/structure/tasks.ts.
/// </summary>
public static class StructureTasks
{
    public const string Planned = "Planned";
    public const string InProgress = "InProgress";
    public const string Completed = "Completed";

    /// <summary>Planned – 0%, InProgress – powyżej 0 i poniżej 100%, Completed – wyłącznie 100%.</summary>
    public static string StatusOf(decimal percentComplete) =>
        percentComplete >= 100 ? Completed : percentComplete > 0 ? InProgress : Planned;

    /// <summary>
    /// „% Complete (Tasks)” rodzica: Σ (Weight × PercentComplete) / 100 – suma wag pod rodzicem = 100. Bez zadań – null.
    /// </summary>
    public static decimal? ParentPercent(IEnumerable<StructureTask> tasks)
    {
        var list = tasks.ToList();
        return list.Count == 0 ? null : list.Sum(t => t.Weight * t.PercentComplete) / 100m;
    }

    /// <summary>Zakres dat dozwolony dla zadań wiersza: Baseline Start / Finish wiersza, a bez nich – WP, w którym leży wiersz.</summary>
    public static (DateOnly? Start, DateOnly? Finish) ParentRange(IReadOnlyList<StructureRow> rows, StructureRow parent)
    {
        if (parent.Start is not null || parent.Finish is not null)
            return (Parse(parent.Start), Parse(parent.Finish));
        if (parent.InheritedWp is { } wp)
        {
            var byId = rows.ToDictionary(r => r.Id);
            for (var id = parent.ParentId; id is not null && byId.TryGetValue(id, out var ancestor); id = ancestor.ParentId)
                if (string.Equals(ancestor.Wp, wp, StringComparison.OrdinalIgnoreCase))
                    return (Parse(ancestor.Start), Parse(ancestor.Finish));
        }
        return (null, null);
    }

    /// <summary>Wiersz rodzica zadania w tabeli struktury (węzeł nakładki – po kluczu, wiersz P1S – po kodzie); null – brak.</summary>
    public static StructureRow? ParentRow(IReadOnlyList<StructureRow> rows, StructureTask task) =>
        task.ParentKey is { } key
            ? rows.FirstOrDefault(r => r.Kind == GridRowKind.Objective && r.NodeKey == key)
            : rows.FirstOrDefault(r => r.Kind == GridRowKind.P1s && string.Equals(r.P1s, task.ParentP1s, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Kontrola zadań przed zapisem struktury: nazwa, jeden rodzic (istniejący węzeł nakładki albo wiersz P1S – nie korzeń),
    /// Weight &gt; 0, % Complete 0–100, suma wag pod rodzicem = 100, daty w zakresie rodzica (rows – tabela struktury; null –
    /// bez kontroli dat i wierszy P1S), start nie później niż koniec. ERROR blokuje zapis.
    /// </summary>
    public static List<Issue> Validate(IReadOnlyList<StructureTask> tasks, PoTree tree, IReadOnlyList<StructureRow>? rows)
    {
        var issues = new List<Issue>();
        var keys = new HashSet<long>();
        foreach (var task in tasks)
        {
            var at = string.IsNullOrWhiteSpace(task.Name) ? "Zadanie" : task.Name.Trim();
            if (!keys.Add(task.Key))
                issues.Add(Issue.Error("Zadanie występuje więcej niż raz", at));
            if (string.IsNullOrWhiteSpace(task.Name))
                issues.Add(Issue.Error("Zadanie bez nazwy", at));
            if ((task.ParentKey is null) == string.IsNullOrWhiteSpace(task.ParentP1s))
                issues.Add(Issue.Error("Zadanie musi mieć jeden element nadrzędny (węzeł struktury albo element P1S) – nie może być na najwyższym poziomie", at));
            else if (task.ParentKey is { } key && tree.Find(key) is null)
                issues.Add(Issue.Error("Węzeł nadrzędny zadania nie istnieje w strukturze", at));
            if (task.Weight <= 0)
                issues.Add(Issue.Error($"Waga zadania musi być większa od 0 (jest {Number(task.Weight)})", at));
            if (task.PercentComplete is < 0 or > 100)
                issues.Add(Issue.Error($"% Complete zadania musi być w zakresie 0–100 (jest {Number(task.PercentComplete)})", at));
            if (task.BaselineStart > task.BaselineFinish)
                issues.Add(Issue.Error("Baseline Start zadania jest późniejszy niż Baseline Finish", at));
            if (task.ActualStart > task.ActualFinish)
                issues.Add(Issue.Error("Actual Start zadania jest późniejszy niż Actual Finish", at));
        }

        foreach (var group in tasks.Where(t => (t.ParentKey is null) != string.IsNullOrWhiteSpace(t.ParentP1s))
                     .GroupBy(t => t.ParentKey is { } k ? $"po:{k}" : $"p1s:{t.ParentP1s!.Trim().ToUpperInvariant()}"))
        {
            var first = group.First();
            var parent = rows is null ? null : ParentRow(rows, first);
            var parentName = first.ParentKey is { } key ? tree.Find(key)?.Name ?? $"węzeł {key}" : parent?.P1s ?? first.ParentP1s!.Trim();
            var sum = group.Sum(t => t.Weight);
            if (Math.Round(sum, 2) != 100m)
                issues.Add(Issue.Error($"Suma wag zadań pod „{parentName}” wynosi {Number(sum)} – musi wynosić 100", parentName));

            if (rows is null)
                continue;
            if (parent is null)
            {
                // Wiersz P1S zależy od LOG.WBS (PZLPROD) – jego brak nie blokuje zapisu struktury; nowy węzeł nie ma jeszcze wiersza.
                if (first.ParentKey is null)
                    issues.Add(Issue.Warning($"Elementu P1S {parentName} nie ma w tabeli struktury – zadania pod nim nie są widoczne", parentName));
                continue;
            }
            var (start, finish) = ParentRange(rows, parent);
            if (start is null && finish is null)
                continue;
            foreach (var task in group)
                foreach (var (label, date) in new[] { ("Baseline Start", task.BaselineStart), ("Baseline Finish", task.BaselineFinish),
                             ("Actual Start", task.ActualStart), ("Actual Finish", task.ActualFinish) })
                    if (date is { } d && (d < start || d > finish))
                        issues.Add(Issue.Error($"{label} zadania ({Day(d)}) poza zakresem dat „{parentName}” ({Day(start)} – {Day(finish)})", task.Name.Trim()));
        }
        return issues;
    }

    /// <summary>
    /// Zadania WP dla CAM-a: zadania, których wiersz rodzica to wiersz WP albo wiersz w jego wnętrzu (Wp albo InheritedWp – ten WP);
    /// kolejność wierszy struktury, potem SortOrder. Zadanie bez wiersza rodzica w tabeli (np. brak wiersza P1S) – pominięte.
    /// </summary>
    public static List<(StructureTask Task, StructureRow Parent)> ForWp(IReadOnlyList<StructureRow> rows, IReadOnlyList<StructureTask> tasks, string wp)
    {
        bool Same(string? a) => string.Equals(a?.Trim(), wp.Trim(), StringComparison.OrdinalIgnoreCase);
        var position = rows.Select((r, i) => (r.Id, i)).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().i);
        return [.. tasks.Select(t => (Task: t, Parent: ParentRow(rows, t)))
            .Where(x => x.Parent is { } p && (Same(p.Wp) || Same(p.InheritedWp)))
            .Select(x => (x.Task, Parent: x.Parent!))
            .OrderBy(x => position[x.Parent.Id]).ThenBy(x => x.Task.SortOrder).ThenBy(x => x.Task.TaskId)];
    }

    /// <summary>
    /// Kontrola postępu zadań od CAM-a (zadanie po zmianie i wiersz rodzica): % Complete 0–100, Actual Start nie później niż Actual
    /// Finish, daty rzeczywiste w zakresie dat rodzica (ParentRange). Zwraca komunikaty błędów (pusta – zapis dozwolony).
    /// </summary>
    public static List<string> ValidateProgress(IReadOnlyList<StructureRow> rows, IEnumerable<(StructureTask Task, StructureRow Parent)> updated)
    {
        var errors = new List<string>();
        foreach (var (task, parent) in updated)
        {
            var at = task.Name.Trim();
            if (task.PercentComplete is < 0 or > 100)
                errors.Add($"{at}: % Complete musi być w zakresie 0–100 (jest {Number(task.PercentComplete)})");
            if (task.ActualStart > task.ActualFinish)
                errors.Add($"{at}: Actual Start jest późniejszy niż Actual Finish");
            var (start, finish) = ParentRange(rows, parent);
            foreach (var (label, date) in new[] { ("Actual Start", task.ActualStart), ("Actual Finish", task.ActualFinish) })
                if (date is { } d && (d < start || d > finish))
                    errors.Add($"{at}: {label} ({Day(d)}) poza zakresem dat „{parent.Name}” ({Day(start)} – {Day(finish)})");
        }
        return errors;
    }

    private static DateOnly? Parse(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Day(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "…";

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.GetCultureInfo("pl-PL"));
}
