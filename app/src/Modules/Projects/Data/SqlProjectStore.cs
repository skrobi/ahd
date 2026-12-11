using Dapper;
using Microsoft.Data.SqlClient;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;

namespace PzlEv.Modules.Projects.Data;

/// <summary>
/// Projekty w bazie: META_Project (wersje projektu), META_PerformanceObjective (wersje węzłów nakładki; NodeId
/// i ProjectId z sekwencji META_LogicalId) i META_StructureTask (wersje zadań pod węzłami – TaskId z tej samej sekwencji).
/// Historia na osi technicznej – RecordedAt / SupersededAt.
/// </summary>
public sealed class SqlProjectStore(SqlDatabase db, IClock clock, ICurrentUser user) : IProjectStore
{
    private const string NodeColumns =
        "NodeId, Version, ParentNodeId, NodeLevel, SortOrder, IsVirtual, ProjectDefinition, WbsElement, Name, PersonResponsible, "
        + "ProfitCenter, LegacyWbs, PerformanceObligation, SacObjNumber, IsStatistical, IsAcctAsstElement";

    private string ProjectTable => db.Table("meta.Project");

    private string NodeTable => db.Table("meta.PerformanceObjective");

    private string TaskTable => db.Table("meta.StructureTask");

    /// <summary>Tabele z wierszami programu (kolumna Project): słowniki programu (ProjectDictionaries.Tables), Cost Category programu, nakładka.</summary>
    private static readonly string[] ProjectTables =
        ["dict.WpCam", "dict.ScheduleBudget", "dict.WbsCategory", "dict.Exclusion", "dict.ProjectSource", "dict.ProjectSetting", "dict.CostCategory",
         "meta.PerformanceObjective", "meta.StructureTask"];

    public IReadOnlyList<ProjectInfo> Projects()
    {
        using var connection = db.Open();
        return connection.Query<ProjectRow>($"SELECT ProjectId, Version, Code, Name, ProjectType, RecordedAt, RecordedBy FROM {ProjectTable} WHERE SupersededAt IS NULL AND Active = 1 ORDER BY Code")
            .Select(r => r.ToInfo()).ToList();
    }

    public int Delete(string code) =>
        db.InTransaction((connection, transaction) =>
        {
            var deleted = 0;
            // Przebiegi programu: dane uruchomień (po PinId), uruchomienia, przebiegi.
            var pins = $"SELECT p.PinId FROM {db.Table(DbTables.RunPin)} p JOIN {db.Table(DbTables.Run)} r ON r.RunId = p.RunId WHERE r.Project = @code";
            foreach (var table in new[] { DbTables.RunBalance, DbTables.RunBalanceEv, DbTables.RunCostAssignment, DbTables.RunIssue, "meta.RunStep" })
                deleted += connection.Execute($"DELETE FROM {db.Table(table)} WHERE PinId IN ({pins})", new { code }, transaction, commandTimeout: 1800);
            deleted += connection.Execute($"DELETE FROM {db.Table(IndicatorsTable)} WHERE Project = @code", new { code }, transaction);
            deleted += connection.Execute($"DELETE FROM {db.Table(DbTables.RunPin)} WHERE RunId IN (SELECT RunId FROM {db.Table(DbTables.Run)} WHERE Project = @code)",
                new { code }, transaction);
            deleted += connection.Execute($"DELETE FROM {db.Table(DbTables.Run)} WHERE Project = @code", new { code }, transaction);
            // Estymacje CAM programu (wiersze lat i historia – ON DELETE CASCADE).
            deleted += connection.Execute($"DELETE FROM {db.Table("cam.Estimate")} WHERE Project = @code", new { code }, transaction);
            deleted += connection.Execute($"DELETE FROM {db.Table("cam.Notification")} WHERE Project = @code", new { code }, transaction);
            // Słowniki programu z historią (wiersze globalnych słowników mają Project NULL – zostają), nakładka, rejestracja programu.
            foreach (var table in ProjectTables)
                deleted += connection.Execute($"DELETE FROM {db.Table(table)} WHERE Project = @code", new { code }, transaction);
            deleted += connection.Execute($"DELETE FROM {ProjectTable} WHERE Code = @code", new { code }, transaction);
            return deleted;
        });

    public ProjectInfo? Find(string code)
    {
        using var connection = db.Open();
        return connection.QuerySingleOrDefault<ProjectRow>(
            $"SELECT ProjectId, Version, Code, Name, ProjectType, RecordedAt, RecordedBy FROM {ProjectTable} WHERE SupersededAt IS NULL AND Code = @code",
            new { code })?.ToInfo();
    }

    public PoTree Objectives(string code)
    {
        using var connection = db.Open();
        return new PoTree(ReadNodes(connection, null, code, lockRows: false).Select(r => r.ToNode()));
    }

    public IReadOnlyList<StructureTask> Tasks(string code)
    {
        using var connection = db.Open();
        return ReadTasks(connection, null, code, lockRows: false).Select(r => r.ToTask()).ToList();
    }

    public IReadOnlyDictionary<string, string> WbsOwners(string exceptCode)
    {
        using var connection = db.Open();
        return Owners(connection, null, exceptCode);
    }

    public IReadOnlyDictionary<string, string> P1sOwners(string exceptCode)
    {
        using var connection = db.Open();
        return connection.Query<(string Element, string Project)>(
                $"SELECT P1sElement, Project FROM {db.Table("dict.WpCam")} WHERE SupersededAt IS NULL AND Project <> @exceptCode",
                new { exceptCode })
            .GroupBy(r => r.Element, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Project, StringComparer.OrdinalIgnoreCase);
    }

    public StoreResult Create(string code, string name, string type, PoTree objectives)
    {
        try
        {
            return db.InTransaction((connection, transaction) =>
            {
                var taken = connection.ExecuteScalar<int>(
                    $"SELECT COUNT(*) FROM {ProjectTable} WITH (UPDLOCK, HOLDLOCK) WHERE SupersededAt IS NULL AND Code = @code", new { code }, transaction);
                if (taken > 0)
                    return StoreResult.Rejected($"Program o kodzie {code} już istnieje.");
                if (OwnerConflict(connection, transaction, code, objectives) is { } conflict)
                    return StoreResult.Rejected(conflict);

                var now = clock.Now;
                connection.Execute(
                    $"INSERT INTO {ProjectTable} (ProjectId, Version, Code, Name, ProjectType, Active, RecordedAt, RecordedBy) VALUES (@id, 1, @code, @name, @type, 1, @now, @user)",
                    new { id = db.NextLogicalId(connection, transaction), code, name, type, now, user = user.Account }, transaction);
                var added = InsertNodes(connection, transaction, code, objectives, objectives.Nodes, new Dictionary<long, NodeRow>(), now, new Dictionary<long, long>());
                return new StoreResult(true, null, added, 0, 0);
            });
        }
        catch (SqlException ex) when (SqlDatabase.IsDuplicateKey(ex))
        {
            return StoreResult.Rejected($"Program o kodzie {code} albo element nakładki został w międzyczasie zapisany przez inną osobę – odśwież dane.");
        }
    }

    public StoreResult SaveObjectives(string code, PoTree objectives, IReadOnlyList<StructureTask>? tasks = null)
    {
        try
        {
            return db.InTransaction((connection, transaction) =>
            {
                var current = ReadNodes(connection, transaction, code, lockRows: true).ToDictionary(r => r.NodeId);
                foreach (var node in objectives.Nodes.Where(n => n.NodeId is not null))
                {
                    if (!current.TryGetValue(node.NodeId!.Value, out var existing))
                        return StoreResult.Rejected($"Węzeł „{node.Name}” został w międzyczasie usunięty – odśwież nakładkę.");
                    if (existing.Version != node.Version)
                        return StoreResult.Rejected(string.Equals(existing.RecordedBy, user.Account, StringComparison.OrdinalIgnoreCase)
                            // Ten sam użytkownik – wcześniejszy zapis tej nakładki (np. drugie okno aplikacji, zapis z innego ekranu).
                            ? $"Węzeł „{node.Name}” zapisano już z Twojego konta ({existing.RecordedAt:yyyy-MM-dd HH:mm}) – ta wersja robocza jest starsza (np. drugie okno aplikacji); odśwież nakładkę."
                            : $"Węzeł „{node.Name}” zmienił {existing.RecordedBy} ({existing.RecordedAt:yyyy-MM-dd HH:mm}) – odśwież nakładkę.");
                }
                var currentTasks = ReadTasks(connection, transaction, code, lockRows: true).ToDictionary(r => r.TaskId);
                foreach (var task in tasks?.Where(t => t.TaskId is not null) ?? [])
                {
                    if (!currentTasks.TryGetValue(task.TaskId!.Value, out var existing))
                        return StoreResult.Rejected($"Zadanie „{task.Name}” zostało w międzyczasie usunięte – odśwież strukturę.");
                    if (existing.Version != task.Version)
                        return StoreResult.Rejected($"Zadanie „{task.Name}” zmienił {existing.RecordedBy} ({existing.RecordedAt:yyyy-MM-dd HH:mm}) – odśwież strukturę.");
                }
                if (OwnerConflict(connection, transaction, code, objectives) is { } conflict)
                    return StoreResult.Rejected(conflict);

                var keep = objectives.Nodes.Where(n => n.NodeId is not null).Select(n => n.NodeId!.Value).ToHashSet();
                var removed = current.Keys.Where(id => !keep.Contains(id)).ToList();

                // Identyfikatory nowych węzłów – rodzic może być nowym węzłem.
                var ids = objectives.Nodes.Where(n => n.NodeId is not null).ToDictionary(n => n.Key, n => n.NodeId!.Value);
                var changed = objectives.Nodes
                    .Where(n => n.NodeId is { } id && !current[id].ToNode().SameContent(WithParentIds(n, ids)))
                    .ToList();
                var added = objectives.Nodes.Where(n => n.NodeId is null).ToList();

                var now = clock.Now;
                if (removed.Count + changed.Count + added.Count > 0)
                {
                    foreach (var id in removed.Concat(changed.Select(n => n.NodeId!.Value)))
                    {
                        connection.Execute($"UPDATE {NodeTable} SET SupersededAt = @now, SupersededBy = @user WHERE NodeId = @id AND SupersededAt IS NULL",
                            new { now, user = user.Account, id }, transaction);
                    }
                    InsertNodes(connection, transaction, code, objectives, added.Concat(changed).ToList(), current, now, ids);
                }
                var (tasksAdded, tasksChanged, tasksRemoved) = SaveTasks(connection, transaction, code, tasks, currentTasks, ids, removed.ToHashSet(), now);
                return new StoreResult(true, null, added.Count + tasksAdded, changed.Count + tasksChanged, removed.Count + tasksRemoved);
            });
        }
        catch (SqlException ex) when (SqlDatabase.IsDuplicateKey(ex))
        {
            return StoreResult.Rejected("Element CES nakładki został w międzyczasie zapisany przez inną osobę – odśwież nakładkę.");
        }
    }

    public StoreResult SaveTaskProgress(string code, IReadOnlyList<StructureTask> tasks) =>
        db.InTransaction((connection, transaction) =>
        {
            var current = ReadTasks(connection, transaction, code, lockRows: true).ToDictionary(r => r.TaskId);
            var changed = new List<StructureTask>();
            foreach (var task in tasks)
            {
                if (task.TaskId is not { } id || !current.TryGetValue(id, out var existing))
                    return StoreResult.Rejected($"Zadanie „{task.Name}” zostało w międzyczasie usunięte – odśwież zadania.");
                if (existing.Version != task.Version)
                    return StoreResult.Rejected($"Zadanie „{task.Name}” zmienił {existing.RecordedBy} ({existing.RecordedAt:yyyy-MM-dd HH:mm}) – odśwież zadania.");
                if (!existing.ToTask().SameContent(task))
                    changed.Add(task);
            }
            var now = clock.Now;
            foreach (var task in changed)
                connection.Execute($"UPDATE {TaskTable} SET SupersededAt = @now, SupersededBy = @user WHERE TaskId = @id AND SupersededAt IS NULL",
                    new { now, user = user.Account, id = task.TaskId }, transaction);
            InsertTasks(connection, transaction, code, changed, current, now);
            return new StoreResult(true, null, 0, changed.Count, 0);
        });

    /// <summary>
    /// Zadania po zapisie węzłów: rodzic z klucza węzła (ids – także nowe węzły), zadania pod usuniętym węzłem albo bez węzła
    /// w drzewie – zamknięte (usuwane z rodzicem). tasks null – bez zmian zadań poza zamknięciem tych pod usuniętymi węzłami.
    /// </summary>
    private (int Added, int Changed, int Removed) SaveTasks(SqlConnection connection, SqlTransaction transaction, string code,
        IReadOnlyList<StructureTask>? tasks, IReadOnlyDictionary<long, TaskRow> current, IReadOnlyDictionary<long, long> ids,
        IReadOnlySet<long> removedNodes, DateTimeOffset now)
    {
        bool Alive(long? parentNodeId) => parentNodeId is not { } id || !removedNodes.Contains(id);
        List<StructureTask> target;
        if (tasks is null)
            target = current.Values.Select(r => r.ToTask()).Where(t => Alive(t.ParentKey)).ToList();
        else
        {
            target = [];
            foreach (var task in tasks)
            {
                var copy = task.Copy();
                if (task.ParentKey is { } key)
                {
                    if (!ids.TryGetValue(key, out var nodeId))
                        continue;   // węzeł usunięty w wersji roboczej – zadanie idzie razem z nim
                    copy.ParentKey = nodeId;
                    copy.ParentP1s = null;
                }
                else
                    copy.ParentP1s = task.ParentP1s?.Trim();
                if (Alive(copy.ParentKey))
                    target.Add(copy);
            }
        }
        var keep = target.Where(t => t.TaskId is not null).Select(t => t.TaskId!.Value).ToHashSet();
        var removed = current.Keys.Where(id => !keep.Contains(id)).ToList();
        var changed = target.Where(t => t.TaskId is { } id && !current[id].ToTask().SameContent(t)).ToList();
        var added = target.Where(t => t.TaskId is null).ToList();
        foreach (var id in removed.Concat(changed.Select(t => t.TaskId!.Value)))
            connection.Execute($"UPDATE {TaskTable} SET SupersededAt = @now, SupersededBy = @user WHERE TaskId = @id AND SupersededAt IS NULL",
                new { now, user = user.Account, id }, transaction);
        InsertTasks(connection, transaction, code, added.Concat(changed), current, now);
        return (added.Count, changed.Count, removed.Count);
    }

    /// <summary>Wstawia wersje zadań: nowe (TaskId z sekwencji, wersja 1) i zmienione (wersja + 1 względem current).</summary>
    private void InsertTasks(SqlConnection connection, SqlTransaction transaction, string code, IEnumerable<StructureTask> tasks,
        IReadOnlyDictionary<long, TaskRow> current, DateTimeOffset now)
    {
        static DateTime? Day(DateOnly? d) => d?.ToDateTime(TimeOnly.MinValue);
        foreach (var task in tasks)
        {
            var taskId = task.TaskId ?? db.NextLogicalId(connection, transaction);
            var version = task.TaskId is { } id ? current[id].Version + 1 : 1;
            connection.Execute(
                $"""
                INSERT INTO {TaskTable} (TaskId, Version, Project, ParentNodeId, ParentP1s, SortOrder, Name, Weight, PercentComplete,
                    BaselineStart, BaselineFinish, ActualStart, ActualFinish, RecordedAt, RecordedBy)
                VALUES (@taskId, @version, @code, @parentNodeId, @parentP1s, @sortOrder, @name, @weight, @percent,
                    @baselineStart, @baselineFinish, @actualStart, @actualFinish, @now, @user)
                """,
                new
                {
                    taskId, version, code, parentNodeId = task.ParentKey, parentP1s = task.ParentP1s, sortOrder = task.SortOrder, name = task.Name.Trim(),
                    weight = task.Weight, percent = task.PercentComplete, baselineStart = Day(task.BaselineStart), baselineFinish = Day(task.BaselineFinish),
                    actualStart = Day(task.ActualStart), actualFinish = Day(task.ActualFinish), now, user = user.Account,
                },
                transaction);
        }
    }

    /// <summary>Wstawia wersje węzłów: nowe (NodeId z sekwencji, wersja 1) i zmienione (wersja + 1). Zwraca liczbę wierszy.</summary>
    private int InsertNodes(SqlConnection connection, SqlTransaction transaction, string code, PoTree tree, IReadOnlyList<PoNode> nodes,
        IReadOnlyDictionary<long, NodeRow> current, DateTimeOffset now, Dictionary<long, long> ids)
    {
        // ids – klucz węzła → NodeId; uzupełniane o nowe węzły (rodzic zadań może być nowym węzłem).
        foreach (var node in tree.Nodes.Where(n => n.NodeId is not null))
            ids[node.Key] = node.NodeId!.Value;
        foreach (var node in nodes.Where(n => n.NodeId is null))
            ids[node.Key] = db.NextLogicalId(connection, transaction);
        foreach (var node in nodes)
        {
            var version = node.NodeId is { } id && current.TryGetValue(id, out var existing) ? existing.Version + 1 : 1;
            connection.Execute(
                $"""
                INSERT INTO {NodeTable} (NodeId, Version, Project, ParentNodeId, NodeLevel, SortOrder, IsVirtual, ProjectDefinition, WbsElement, Name,
                    PersonResponsible, ProfitCenter, LegacyWbs, PerformanceObligation, SacObjNumber, IsStatistical, IsAcctAsstElement, RecordedAt, RecordedBy)
                VALUES (@nodeId, @version, @code, @parent, @level, @sortOrder, @isVirtual, @projectDefinition, @wbs, @name,
                    @person, @profitCenter, @legacy, @obligation, @sacObj, @statistical, @acctAsst, @now, @user)
                """,
                new
                {
                    nodeId = ids[node.Key], version, code, parent = node.ParentKey is { } p ? ids[p] : (long?)null, level = node.Level,
                    sortOrder = node.SortOrder, isVirtual = node.IsVirtual, projectDefinition = node.ProjectDefinition,
                    wbs = node.IsVirtual ? null : node.WbsElement, name = node.Name, person = node.PersonResponsible, profitCenter = node.ProfitCenter,
                    legacy = node.LegacyWbs, obligation = node.PerformanceObligation, sacObj = node.SacObjNumber,
                    statistical = node.IsStatistical, acctAsst = node.IsAcctAsstElement, now, user = user.Account,
                },
                transaction);
        }
        return nodes.Count;
    }

    /// <summary>Węzeł z rodzicem jako NodeId (porównanie z wersją w bazie).</summary>
    private static PoNode WithParentIds(PoNode node, IReadOnlyDictionary<long, long> ids)
    {
        var copy = node.Copy();
        copy.ParentKey = node.ParentKey is { } p ? ids.GetValueOrDefault(p, p) : null;
        return copy;
    }

    private string? OwnerConflict(SqlConnection connection, SqlTransaction transaction, string code, PoTree tree)
    {
        var owners = Owners(connection, transaction, code);
        var taken = tree.Nodes
            .Where(n => !n.IsVirtual && n.WbsElement is not null && owners.ContainsKey(n.WbsElement))
            .Select(n => $"{n.WbsElement} ({owners[n.WbsElement!]})")
            .ToList();
        return taken.Count == 0 ? null : $"Elementy CES należą już do nakładki innego programu: {string.Join(", ", taken.Take(10))}{(taken.Count > 10 ? "…" : "")}";
    }

    private Dictionary<string, string> Owners(SqlConnection connection, SqlTransaction? transaction, string exceptCode) =>
        connection.Query<(string Wbs, string Project)>(
                $"SELECT WbsElement, Project FROM {NodeTable} {(transaction is null ? "" : "WITH (UPDLOCK, HOLDLOCK)")} WHERE SupersededAt IS NULL AND WbsElement IS NOT NULL AND Project <> @exceptCode",
                new { exceptCode }, transaction)
            .GroupBy(r => r.Wbs, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Project, StringComparer.OrdinalIgnoreCase);

    private List<NodeRow> ReadNodes(SqlConnection connection, SqlTransaction? transaction, string code, bool lockRows) =>
        connection.Query<NodeRow>(
            $"SELECT {NodeColumns}, RecordedAt, RecordedBy FROM {NodeTable} {(lockRows ? "WITH (UPDLOCK, HOLDLOCK)" : "")} WHERE Project = @code AND SupersededAt IS NULL ORDER BY ParentNodeId, SortOrder",
            new { code }, transaction).ToList();

    private List<TaskRow> ReadTasks(SqlConnection connection, SqlTransaction? transaction, string code, bool lockRows) =>
        connection.Query<TaskRow>(
            $"""
            SELECT TaskId, Version, ParentNodeId, ParentP1s, SortOrder, Name, Weight, PercentComplete, BaselineStart, BaselineFinish,
                ActualStart, ActualFinish, RecordedAt, RecordedBy
            FROM {TaskTable} {(lockRows ? "WITH (UPDLOCK, HOLDLOCK)" : "")} WHERE Project = @code AND SupersededAt IS NULL ORDER BY SortOrder, TaskId
            """,
            new { code }, transaction).ToList();

    private sealed class TaskRow
    {
        public long TaskId { get; set; }
        public int Version { get; set; }
        public long? ParentNodeId { get; set; }
        public string? ParentP1s { get; set; }
        public int SortOrder { get; set; }
        public string Name { get; set; } = "";
        public decimal Weight { get; set; }
        public decimal PercentComplete { get; set; }
        public DateTime? BaselineStart { get; set; }
        public DateTime? BaselineFinish { get; set; }
        public DateTime? ActualStart { get; set; }
        public DateTime? ActualFinish { get; set; }
        public DateTimeOffset RecordedAt { get; set; }
        public string RecordedBy { get; set; } = "";

        private static DateOnly? Day(DateTime? value) => value is { } d ? DateOnly.FromDateTime(d) : null;

        public StructureTask ToTask() => new()
        {
            Key = TaskId, TaskId = TaskId, Version = Version, ParentKey = ParentNodeId, ParentP1s = ParentP1s, SortOrder = SortOrder, Name = Name,
            Weight = Weight, PercentComplete = PercentComplete, BaselineStart = Day(BaselineStart), BaselineFinish = Day(BaselineFinish),
            ActualStart = Day(ActualStart), ActualFinish = Day(ActualFinish),
        };
    }

    private sealed class ProjectRow
    {
        public long ProjectId { get; set; }
        public int Version { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string ProjectType { get; set; } = "";
        public DateTimeOffset RecordedAt { get; set; }
        public string RecordedBy { get; set; } = "";

        public ProjectInfo ToInfo() => new(ProjectId, Version, Code, Name, ProjectType, RecordedAt, RecordedBy);
    }

    private sealed class NodeRow
    {
        public long NodeId { get; set; }
        public int Version { get; set; }
        public long? ParentNodeId { get; set; }
        public int NodeLevel { get; set; }
        public int SortOrder { get; set; }
        public bool IsVirtual { get; set; }
        public string? ProjectDefinition { get; set; }
        public string? WbsElement { get; set; }
        public string Name { get; set; } = "";
        public string? PersonResponsible { get; set; }
        public string? ProfitCenter { get; set; }
        public string? LegacyWbs { get; set; }
        public string? PerformanceObligation { get; set; }
        public string? SacObjNumber { get; set; }
        public bool IsStatistical { get; set; }
        public bool IsAcctAsstElement { get; set; }
        public DateTimeOffset RecordedAt { get; set; }
        public string RecordedBy { get; set; } = "";

        public PoNode ToNode() => new()
        {
            Key = NodeId, NodeId = NodeId, Version = Version, ParentKey = ParentNodeId, Level = NodeLevel, SortOrder = SortOrder,
            IsVirtual = IsVirtual, ProjectDefinition = ProjectDefinition, WbsElement = WbsElement, Name = Name,
            PersonResponsible = PersonResponsible, ProfitCenter = ProfitCenter, LegacyWbs = LegacyWbs,
            PerformanceObligation = PerformanceObligation, SacObjNumber = SacObjNumber, IsStatistical = IsStatistical,
            IsAcctAsstElement = IsAcctAsstElement,
        };
    }

    public (IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows) CostReport(string code, string value)
    {
        using var connection = db.Open();
        using var reader = connection.ExecuteReader(db.Table("rep.ProjectCosts"), new { Project = code, Value = value },
            commandType: System.Data.CommandType.StoredProcedure, commandTimeout: 600);
        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
        var rows = new List<IReadOnlyList<object?>>();
        while (reader.Read())
            rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? null : reader.GetValue(i)).ToList());
        return (columns, rows);
    }

    public IReadOnlyDictionary<string, decimal> CostsByElement(string code, string value)
    {
        using var connection = db.Open();
        return connection.Query<(string WbsElement, decimal? Amount)>(db.Table("rep.ProjectCostsByElement"), new { Project = code, Value = value },
                commandType: System.Data.CommandType.StoredProcedure, commandTimeout: 600)
            .ToDictionary(r => r.WbsElement, r => r.Amount ?? 0, StringComparer.OrdinalIgnoreCase);
    }

    public ElementActuals CostsAndHoursByElement(string code, string value, string hours, DateTimeOffset? asOf = null)
    {
        using var connection = db.Open();
        var rows = connection.Query<(string WbsElement, decimal? Amount, int Rows, decimal? Hours, decimal? Labor, decimal? Material, decimal? MaterialOverhead)>(
                db.Table("rep.ProjectCostsByElement"), new { Project = code, Value = value, Hours = hours, AsOf = asOf },
                commandType: System.Data.CommandType.StoredProcedure, commandTimeout: 600)
            .ToList();
        IReadOnlyDictionary<string, decimal> Of(Func<(string WbsElement, decimal? Amount, int Rows, decimal? Hours, decimal? Labor, decimal? Material, decimal? MaterialOverhead), decimal?> value) =>
            rows.Where(r => value(r) is not null).ToDictionary(r => r.WbsElement, r => value(r)!.Value, StringComparer.OrdinalIgnoreCase);
        return new ElementActuals(rows.ToDictionary(r => r.WbsElement, r => r.Amount ?? 0, StringComparer.OrdinalIgnoreCase),
            Of(r => r.Hours), Of(r => r.Labor), Of(r => r.Material), Of(r => r.MaterialOverhead));
    }

    public NewElementsData NewElements(string code, string value, DateTimeOffset? asOf = null)
    {
        if (value is not ("ValueObjCrcy" or "ValueRepCur"))
            throw new ArgumentException($"Nieznane pole kwoty {value}", nameof(value));
        using var connection = db.Open();
        // Nazwa propozycji – pole CO object name wierszy kanonicznych ACTUALS (brak parsera albo pola – bez nazwy).
        var parser = SqlCanonical.CurrentParser(connection, db, SourceParsers.Actuals);
        var (wbsSlot, nameSlot) = parser is null ? ("NULL", "NULL")
            : (SqlCanonical.SlotOrNull(parser, "WbsElement"), SqlCanonical.SlotOrNull(parser, "CoObjectName"));
        var name = wbsSlot == "NULL" || nameSlot == "NULL" ? "NULL"
            : $"LTRIM(RTRIM(CAST(a.{nameSlot} AS NVARCHAR(400))))";
        var wbs = wbsSlot == "NULL" ? "NULL" : $"a.{wbsSlot}";
        using var grid = connection.QueryMultiple(
            $"""
            SELECT DISTINCT po.WbsElement AS Code INTO #elements FROM {db.Table("meta.PerformanceObjective")} po
            WHERE po.Project = @code AND po.SupersededAt IS NULL AND po.WbsElement IS NOT NULL;
            SELECT b.ProjectDefinition, ISNULL(b.WbsElement, b.ProjectDefinition) AS Element, b.CostElement, b.PartnerObject, b.WbsElement,
                   b.{value} AS Amount, b.TotalQuantity
            INTO #latest
            FROM {db.Table("can.LatestFiles")}('ACTUALS', NULL, @asOf) f
            JOIN {db.Table(DbTables.ActualsBalance)} b ON b.FileId = f.FileId;
            SELECT DISTINCT l.Element AS WbsElement, l.ProjectDefinition INTO #known
            FROM #latest l JOIN #elements e ON e.Code = l.Element WHERE l.ProjectDefinition IS NOT NULL;
            -- Cost elementy rozliczeniowe – słownik efektywny programu (jak REP_ProjectCostsByElement).
            SELECT c.CostElement INTO #settlement
            FROM (SELECT CostElement, IsSettlement,
                         ROW_NUMBER() OVER (PARTITION BY CostElement ORDER BY CASE WHEN Project IS NULL THEN 1 ELSE 0 END) AS rn
                  FROM {db.Table("dict.CostCategory")} WHERE SupersededAt IS NULL AND (Project = @code OR Project IS NULL)) c
            WHERE c.rn = 1 AND c.IsSettlement = 1;

            -- Propozycja: każdy element z wierszem ACTUALS (także tylko z kontami rozliczeniowymi albo wykluczonymi – decyzja
            -- analityka); kwota i godziny jak koszty programu – bez kont rozliczeniowych i wykluczeń.
            SELECT l.Element AS WbsElement, l.ProjectDefinition,
                   ISNULL(SUM(CASE WHEN c.Counted = 1 THEN l.Amount END), 0) AS Amount,
                   ISNULL(SUM(CASE WHEN c.Counted = 1 THEN l.TotalQuantity END), 0) AS Hours
            INTO #new
            FROM #latest l
            CROSS APPLY (SELECT CASE WHEN EXISTS (SELECT 1 FROM #settlement s WHERE s.CostElement = l.CostElement)
                                       OR EXISTS (
                                           SELECT 1 FROM {db.Table("dict.Exclusion")} x
                                           WHERE x.Project = @code AND x.SupersededAt IS NULL
                                             AND (x.CostElement IS NULL OR x.CostElement = l.CostElement)
                                             AND (x.WbsElement IS NULL OR x.WbsElement = l.WbsElement)
                                             AND (x.PartnerObject IS NULL OR x.PartnerObject = l.PartnerObject))
                                     THEN 0 ELSE 1 END AS Counted) c
            WHERE l.ProjectDefinition IN (SELECT k.ProjectDefinition FROM #known k UNION SELECT e.Code FROM #elements e)
              AND NOT EXISTS (SELECT 1 FROM {db.Table("meta.PerformanceObjective")} po WHERE po.SupersededAt IS NULL AND po.WbsElement = l.Element)
            GROUP BY l.Element, l.ProjectDefinition;
            -- Nazwa propozycji – „CO object name” wierszy ACTUALS elementu (najczęstsza; remis – późniejszy wiersz pliku).
            SELECT n.WbsElement, n.ProjectDefinition, n.Amount, n.Hours, nm.Name
            FROM #new n
            OUTER APPLY (SELECT TOP (1) {name} AS Name
                         FROM {db.Table("can.LatestFiles")}('ACTUALS', NULL, @asOf) f
                         JOIN {db.Table(DbTables.CanonicalRow)} a ON a.FileId = f.FileId AND a.ParserId = @parserId
                         WHERE {wbs} = n.WbsElement AND NULLIF({name}, N'') IS NOT NULL
                         GROUP BY {name}
                         ORDER BY COUNT(*) DESC, MAX(a.RowNumber) DESC) nm
            ORDER BY 1;
            SELECT WbsElement, ProjectDefinition FROM #known ORDER BY 1;
            """, new { code, asOf, parserId = parser?.ParserId ?? 0 }, commandTimeout: 600);
        var rows = grid.Read<NewElementActuals>().ToList();
        var known = grid.Read<ElementDefinition>().ToList();
        return new NewElementsData(rows, known);
    }

    public IReadOnlyList<CasCostRow> CasCosts(string code, DateTimeOffset? asOf = null)
    {
        using var connection = db.Open();
        return connection.Query<CasCostRow>(db.Table("rep.ProjectCasCosts"), new { Project = code, AsOf = asOf },
            commandType: System.Data.CommandType.StoredProcedure, commandTimeout: 600).ToList();
    }

    /// <summary>Wskaźniki programu zapisane po zakończonym uruchomieniu przebiegu (migracja 066).</summary>
    private const string IndicatorsTable = "run.Indicators";

    public void SaveIndicators(string code, long pinId, string payload) =>
        db.InTransaction((connection, transaction) => connection.Execute(
            $"""
            UPDATE {db.Table(IndicatorsTable)} WITH (UPDLOCK, SERIALIZABLE) SET Project = @code, SavedAt = @at, SavedBy = @by, Payload = @payload WHERE PinId = @pinId;
            IF @@ROWCOUNT = 0
                INSERT INTO {db.Table(IndicatorsTable)} (PinId, Project, SavedAt, SavedBy, Payload) VALUES (@pinId, @code, @at, @by, @payload);
            """, new { code, pinId, at = clock.Now, by = user.Account, payload }, transaction));

    public SavedIndicators? Indicators(string code)
    {
        using var connection = db.Open();
        return connection.QueryFirstOrDefault<SavedIndicators>(
            $"SELECT TOP (1) PinId, SavedAt, SavedBy, Payload FROM {db.Table(IndicatorsTable)} WHERE Project = @code ORDER BY PinId DESC",
            new { code });
    }

    public ApprovedActuals? ApprovedActuals(string code)
    {
        using var connection = db.Open();
        return connection.QueryFirstOrDefault<ApprovedActuals>(
            $"""
            SELECT TOP (1) r.Code AS RunCode, p.PinNo, pin.FinishedAt AS AsOf, a.ActedBy AS ApprovedBy, a.Comment
            FROM {db.Table(DbTables.RunPin)} p
            JOIN {db.Table(DbTables.Run)} r ON r.RunId = p.RunId
            JOIN {db.Table("meta.RunStep")} pin ON pin.PinId = p.PinId AND pin.Action = @pin AND pin.Status = @done AND pin.FinishedAt IS NOT NULL
            -- etap decydujący: Zatwierdzenie ACTUALS, a w uruchomieniu bez niego – pierwszy etap walidacji (walidacja ACTUALS)
            CROSS APPLY (SELECT TOP (1) s.Status, s.ActedBy, s.Comment FROM {db.Table("meta.RunStep")} s
                         WHERE s.PinId = p.PinId
                           AND (s.Action = @approve
                                OR s.Action = @checks AND NOT EXISTS (SELECT 1 FROM {db.Table("meta.RunStep")} x WHERE x.PinId = p.PinId AND x.Action = @approve))
                         ORDER BY CASE WHEN s.Action = @approve THEN 0 ELSE 1 END, s.StepNo) a
            WHERE r.Project = @code AND p.Rows IS NOT NULL AND a.Status = @done
            ORDER BY pin.FinishedAt DESC, p.PinId DESC
            """, new { code, approve = RunActions.ApproveActuals, checks = RunActions.Checks, pin = RunActions.Pin, done = RunStepStatuses.Done });
    }

    public IReadOnlyList<string> CurrenciesOf(IReadOnlyCollection<string> definitions, string currencyField)
    {
        if (definitions.Count == 0)
            return [];
        var column = currencyField == "ReportCurrency" ? "ReportCurrency" : "ObjectCurrency";
        using var connection = db.Open();
        return connection.Query<string>(
            $"""
            SELECT DISTINCT b.{column}
            FROM (SELECT DISTINCT LTRIM(RTRIM(value)) AS Code FROM STRING_SPLIT(@codes, '|') WHERE LTRIM(RTRIM(value)) <> N'') d
            JOIN {db.Table("can.ActualsBalance")} b ON ISNULL(b.WbsElement, b.ProjectDefinition) = d.Code
            JOIN {db.Table("can.LatestFiles")}('ACTUALS', NULL, NULL) f ON f.FileId = b.FileId
            WHERE b.{column} IS NOT NULL AND b.{column} <> N''
            ORDER BY 1
            """, new { codes = string.Join('|', definitions.Where(d => !d.Contains('|'))) }).ToList();
    }

    public IReadOnlyList<string> ProjectCurrencies(string code, string currencyField)
    {
        var column = currencyField == "ReportCurrency" ? "ReportCurrency" : "ObjectCurrency";
        using var connection = db.Open();
        return connection.Query<string>(
            $"""
            SELECT DISTINCT b.{column}
            FROM (SELECT DISTINCT po.WbsElement AS Code FROM {db.Table("meta.PerformanceObjective")} po
                  WHERE po.Project = @code AND po.SupersededAt IS NULL AND po.WbsElement IS NOT NULL) d
            JOIN {db.Table("can.ActualsBalance")} b ON ISNULL(b.WbsElement, b.ProjectDefinition) = d.Code
            JOIN {db.Table("can.LatestFiles")}('ACTUALS', NULL, NULL) f ON f.FileId = b.FileId
            WHERE b.{column} IS NOT NULL AND b.{column} <> N''
            ORDER BY 1
            """, new { code }).ToList();
    }

    public IReadOnlyList<ActualsFile> ActualsFiles()
    {
        using var connection = db.Open();
        return connection.Query<ActualsFile>(
            $"SELECT f.FileName, f.ModifiedAt AS ReportAt, f.ImportedAt, s.ModifiedAt AS SeenReportAt, s.CheckedAt " +
            $"FROM {db.Table("can.LatestFiles")}('ACTUALS', NULL, NULL) f " +
            $"OUTER APPLY (SELECT TOP (1) x.ModifiedAt, b.StartedAt AS CheckedAt FROM {db.Table("meta.SourceFileSeen")} x " +
            $"  JOIN {db.Table("meta.ImportBatch")} b ON b.BatchId = x.BatchId " +
            $"  WHERE x.Location = f.Location AND x.FileName = f.FileName AND x.Decision IN @decisions ORDER BY x.Id DESC) s",
            new { decisions = new[] { FileDecisions.Imported, FileDecisions.Skipped, FileDecisions.Duplicate } }).ToList();
    }
}
