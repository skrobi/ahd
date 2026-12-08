using System.IO;
using Dapper;
using PzlEv.Shared.Models.PzlProd;

namespace PzlEv.Shared.Utils.Data.Sql;

/// <summary>
/// PZLPROD przez SQL (pzl-ev.json, Environments.&lt;Env&gt;.PzlProd; schemat LOG): kolumny czytane jako tekst – zapytanie
/// nie zależy od typów w źródle (np. PSPNR liczbowy albo tekstowy, Z_ACTIVE bit albo znak).
/// </summary>
public sealed class SqlPzlProdSource(SqlDatabase db) : IPzlProdSource
{
    private const int Timeout = 300;

    private string Wbs => db.Table("WBS");

    private string WbsDic => db.Table("WBS_DIC");

    public IReadOnlyList<P1sElement> Elements()
    {
        using var connection = db.Open();
        return connection.Query<ElementRow>(
                $"""
                SELECT CAST(PSPNR AS NVARCHAR(50)) AS Pspnr, CAST(PARENT AS NVARCHAR(50)) AS Parent, TRY_CAST(STUFE AS INT) AS Level,
                       CAST(WBS_ELEMENT AS NVARCHAR(100)) AS WbsElement, CAST(PROJORG AS NVARCHAR(100)) AS ProjOrg,
                       CAST(PROJECT AS NVARCHAR(100)) AS Project, CAST(PROJNAME AS NVARCHAR(400)) AS ProjectName,
                       CAST(LTXA1 AS NVARCHAR(400)) AS Name, CAST(Z_OPIS AS NVARCHAR(400)) AS GroupDescription,
                       CAST(PRCTR AS NVARCHAR(50)) AS ProfitCenter, CAST(Z_KAT_ZBIORCZA AS NVARCHAR(200)) AS CategoryGroup,
                       CAST(Z_KATEGORIA AS NVARCHAR(200)) AS Category, CAST(Z_ACTIVE AS NVARCHAR(10)) AS ActiveFlag,
                       CAST(LOEKZ AS NVARCHAR(10)) AS DeletionFlag
                FROM {Wbs}
                """,
                commandTimeout: Timeout)
            .Select(r => new P1sElement(T(r.Pspnr), T(r.Parent), r.Level, T(r.WbsElement), T(r.ProjOrg), T(r.Project), T(r.ProjectName),
                T(r.Name), T(r.GroupDescription), T(r.ProfitCenter), T(r.CategoryGroup), T(r.Category), T(r.ActiveFlag), T(r.DeletionFlag)))
            .ToList();
    }

    public IReadOnlyList<P1sGroup> Groups()
    {
        using var connection = db.Open();
        return connection.Query<GroupRow>(
                $"""
                SELECT CAST(Z_PROJECT AS NVARCHAR(100)) AS Project, CAST(Z_GRP AS NVARCHAR(50)) AS Grouping,
                       CAST(Z_OPIS AS NVARCHAR(400)) AS Description, CAST(Z_KATEGORIA AS NVARCHAR(200)) AS Category,
                       CAST(Z_KAT_ZBIORCZA AS NVARCHAR(200)) AS CategoryGroup, CAST(Z_INFO AS NVARCHAR(400)) AS Info
                FROM {WbsDic}
                """,
                commandTimeout: Timeout)
            .Select(r => new P1sGroup(T(r.Project), T(r.Grouping), T(r.Description), T(r.Category), T(r.CategoryGroup), T(r.Info)))
            .ToList();
    }

    public PzlProdCheck Check()
    {
        using var connection = db.Open();
        var elements = connection.ExecuteScalar<int>($"SELECT COUNT(*) FROM {Wbs}", commandTimeout: Timeout);
        var groups = connection.ExecuteScalar<int>($"SELECT COUNT(*) FROM {WbsDic}", commandTimeout: Timeout);
        var flags = connection.Query<FlagRow>(
                $"""
                SELECT 'Z_ACTIVE' AS [Column], CAST(Z_ACTIVE AS NVARCHAR(10)) AS Value, COUNT(*) AS [Rows] FROM {Wbs} GROUP BY CAST(Z_ACTIVE AS NVARCHAR(10))
                UNION ALL
                SELECT 'LOEKZ', CAST(LOEKZ AS NVARCHAR(10)), COUNT(*) FROM {Wbs} GROUP BY CAST(LOEKZ AS NVARCHAR(10))
                """,
                commandTimeout: Timeout)
            .Select(r => new PzlProdFlagValue(r.Column, T(r.Value), r.Rows))
            .OrderBy(f => f.Column).ThenByDescending(f => f.Rows)
            .ToList();
        return new PzlProdCheck(elements, groups, flags);
    }

    /// <summary>
    /// Odczyt na żywo zakresu projektu – zapytanie sql/pzlprod/produkcja.sql (wbudowane, kroki „-- @krok”): PSPNR, reguły wydzieleń
    /// i parametry do tabel tymczasowych sesji (bez praw zapisu w PZLPROD), wynik – godziny i daty po elemencie (P1S albo
    /// wydzielenie) i materiały po PSPNR (docs/zrodla-danych.md, rozdz. 6). Produktywność IPT (niezależna od programu) – raz na dzień
    /// i okno (Productivity); filtr PSPNR w typie kolumny widoku (KeyFilter); czas każdego kroku – log „PZLPROD produkcja”.
    /// </summary>
    public IReadOnlyList<ProductionValues> Production(IReadOnlyCollection<string> pspnrs, IReadOnlyCollection<VirtualRule> rules, ProductionParameters parameters)
    {
        static long? Number(string value) => long.TryParse(value.Trim(), out var number) ? number : null;
        var keys = pspnrs.Select(Number).OfType<long>().Distinct().ToList();
        if (keys.Count == 0)
            return [];
        var steps = new StepTimer();
        using var connection = db.Open();
        connection.Execute(
            """
            CREATE TABLE #pspnr (PSPNR BIGINT NOT NULL PRIMARY KEY);
            CREATE TABLE #rule (Code NVARCHAR(100) NOT NULL, PSPNR BIGINT NOT NULL, SWBS NVARCHAR(100) NULL, CPLGR NVARCHAR(100) NULL, ARBPL NVARCHAR(100) NULL);
            CREATE TABLE #djk (Prefix NVARCHAR(20) NOT NULL, Share DECIMAL(9,6) NOT NULL);
            CREATE TABLE #delivered (Status NVARCHAR(20) NOT NULL);
            """);
        foreach (var chunk in keys.Chunk(1000))   // liczby – literały bezpieczne; 1000 wierszy na INSERT … VALUES
            connection.Execute($"INSERT INTO #pspnr (PSPNR) VALUES {string.Join(", ", chunk.Select(k => $"({k})"))};");
        connection.Execute("INSERT INTO #rule (Code, PSPNR, SWBS, CPLGR, ARBPL) VALUES (@Code, @Pspnr, @Swbs, @Cplgr, @Arbpl);",
            rules.Where(r => Number(r.Pspnr) is not null).Select(r => new { r.Code, Pspnr = Number(r.Pspnr), r.Swbs, r.Cplgr, r.Arbpl }));
        connection.Execute("INSERT INTO #djk (Prefix, Share) VALUES (@Prefix, @Share);", parameters.Djk.Select(d => new { d.Prefix, d.Share }));
        connection.Execute("INSERT INTO #delivered (Status) VALUES (@Status);", parameters.DeliveredStatuses.Select(s => new { Status = s }));

        var productivity = steps.Time("produktywność IPT", () => Productivity(connection, parameters.ProductivityMonths));
        connection.Execute(Step("produktywnosc_tabela"), commandTimeout: Timeout);
        connection.Execute("INSERT INTO #productivity (IPT, Factor) VALUES (@Ipt, @Factor);", productivity, commandTimeout: Timeout);
        var (ahdd, apd) = steps.Time("klucze PSPNR", () => (KeyFilter(connection, "vAHDD", "a", "#ahddKey"), KeyFilter(connection, "vAPD", "v", "#apdKey")));
        steps.Time("operacje vAHDD", () => connection.Execute(Step("operacje").Replace("$(ahddFilter)", ahdd), commandTimeout: Timeout));
        steps.Time("materiały vAPD", () => connection.Execute(Step("materialy").Replace("$(apdFilter)", apd), commandTimeout: Timeout));

        var (hours, materials, undelivered, etcByYear) = steps.Time("wyniki", () =>
        {
            using var results = connection.QueryMultiple(Step("wyniki"), new { divideZClo = parameters.DivideByZClo }, commandTimeout: Timeout);
            var hourRows = results.Read<HoursRow>().ToList();
            var materialRows = results.Read<MaterialRow>().ToDictionary(r => r.Pspnr);
            var byDeliveryYear = results.Read<(string Pspnr, int? DeliveryYear, decimal Value)>().GroupBy(r => r.Pspnr)
                .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<int, decimal>)g.ToDictionary(r => r.DeliveryYear ?? 0, r => r.Value));
            var byPlanYear = results.Read<(string Pspnr, string? VirtualCode, int? PlanYear, decimal EtcHours)>().GroupBy(r => (r.Pspnr, r.VirtualCode))
                .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<int, decimal>)g.ToDictionary(r => r.PlanYear ?? 0, r => r.EtcHours));
            return (hourRows, materialRows, byDeliveryYear, byPlanYear);
        });
        Logger.Information("PZLPROD produkcja: {Count} PSPNR, filtr PSPNR vAHDD {Ahdd}, vAPD {Apd} – {Steps}", keys.Count,
            ahdd == NoFilter ? "brak" : "tak", apd == NoFilter ? "brak" : "tak", steps.Summary);
        // Materiały – na elemencie P1S, nie na wydzieleniu.
        ProductionValues WithMaterials(ProductionValues v, MaterialRow? m) => m is null || v.VirtualCode is not null ? v
            : v with { ActualMaterial = m.Delivered, MaterialValue = m.Value, MaterialFee = m.Fee, Parts = m.Parts, PartsDelivered = m.PartsDelivered,
                NextDeliveryYear = m.NextDeliveryYear, UndeliveredByYear = undelivered.GetValueOrDefault(m.Pspnr) };
        var values = hours.Select(h => WithMaterials(new ProductionValues(h.Pspnr, h.AcHours, h.BacHours, h.EvHours, null, h.VirtualCode,
                h.ActualStart is { } start ? DateOnly.FromDateTime(start) : null, h.ActualFinish is { } finish ? DateOnly.FromDateTime(finish) : null,
                h.EtcHours, PlanStart: h.PlanStart is { } planStart ? DateOnly.FromDateTime(planStart) : null,
                PlanFinish: h.PlanFinish is { } planFinish ? DateOnly.FromDateTime(planFinish) : null,
                EtcByYear: etcByYear.GetValueOrDefault((h.Pspnr, h.VirtualCode))), materials.GetValueOrDefault(h.Pspnr)))
            .ToList();
        values.AddRange(materials.Values.Where(m => !hours.Any(h => h.VirtualCode is null && h.Pspnr == m.Pspnr))
            .Select(m => WithMaterials(new ProductionValues(m.Pspnr, null, null, null, null), m)));
        return values;
    }

    private static readonly Serilog.ILogger Logger = Serilog.Log.ForContext("Module", "pzlprod");

    private const string NoFilter = "1 = 1";

    // Produktywność IPT (Σ CzTechPon ÷ Σ CzRzecz z vAHDD_PL_CPI w oknie) – ta sama dla każdego programu: odczyt raz na dzień i okno.
    private readonly Lock _productivityGate = new();
    private (int Months, DateOnly Day, IReadOnlyList<ProductivityRow> Rows)? _productivity;

    private IReadOnlyList<ProductivityRow> Productivity(System.Data.IDbConnection connection, int months)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        lock (_productivityGate)
            if (_productivity is { } cached && cached.Months == months && cached.Day == today)
                return cached.Rows;
        var rows = connection.Query<ProductivityRow>(Step("produktywnosc"), new { months }, commandTimeout: Timeout).ToList();
        lock (_productivityGate)
            _productivity = (months, today, rows);
        return rows;
    }

    /// <summary>Wiersz produktywności IPT – wartości w typach źródła (wstawiane z powrotem do #productivity bez zmiany typu).</summary>
    private sealed class ProductivityRow
    {
        public object? Ipt { get; set; }
        public object? Factor { get; set; }
    }

    /// <summary>Typ kolumny PSPNR widoku (sys.columns): nazwa, długość, precyzja, skala; null – brak kolumny albo odczytu.</summary>
    private sealed record KeyColumn(string TypeName, int MaxLength, int Precision, int Scale);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, KeyColumn?> _keyColumns = new();

    /// <summary>
    /// Filtr PSPNR widoku bez funkcji na kolumnie (serwer może szukać po PSPNR zamiast czytać cały widok): tabela keyTable w typie
    /// i sortowaniu kolumny widoku, wypełniona PSPNR zakresu – liczba (typ liczbowy) albo tekst z zerami wiodącymi do długości kolumny
    /// i bez nich (typ tekstowy). Dopasowanie elementu zostaje w zapytaniu (TRY_CONVERT) – filtr tylko zawęża odczyt. Inny typ – bez filtra.
    /// </summary>
    private string KeyFilter(System.Data.IDbConnection connection, string view, string alias, string keyTable)
    {
        var table = db.Table(view);
        var column = _keyColumns.GetOrAdd(table, t =>
        {
            try
            {
                return connection.QueryFirstOrDefault<KeyColumn>(
                    """
                    SELECT TYPE_NAME(c.system_type_id) AS TypeName, CAST(c.max_length AS INT) AS MaxLength,
                           CAST(c.precision AS INT) AS Precision, CAST(c.scale AS INT) AS Scale
                    FROM sys.columns c
                    WHERE c.object_id = OBJECT_ID(@t) AND c.name = 'PSPNR'
                    """, new { t }, commandTimeout: Timeout);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Warning(ex, "PZLPROD: typ kolumny PSPNR {Table} – odczyt bez filtra PSPNR", t);
                return null;
            }
        });
        string? fill = column?.TypeName.ToLowerInvariant() switch
        {
            "tinyint" or "smallint" or "int" or "bigint" =>
                $"SELECT DISTINCT TRY_CONVERT({column!.TypeName}, p.PSPNR) FROM #pspnr p WHERE TRY_CONVERT({column.TypeName}, p.PSPNR) IS NOT NULL",
            "decimal" or "numeric" =>
                $"SELECT DISTINCT TRY_CONVERT({column!.TypeName}({column.Precision},{column.Scale}), p.PSPNR) FROM #pspnr p " +
                $"WHERE TRY_CONVERT({column.TypeName}({column.Precision},{column.Scale}), p.PSPNR) IS NOT NULL",
            "char" or "varchar" or "nchar" or "nvarchar" => Text(column!.TypeName.StartsWith('n') ? column.MaxLength / 2 : column.MaxLength),
            _ => null,
        };
        if (fill is null)
            return NoFilter;
        connection.Execute($"SELECT TOP (0) {alias}.PSPNR INTO {keyTable} FROM {table} {alias} WHERE 1 = 0; INSERT INTO {keyTable} (PSPNR) {fill};",
            commandTimeout: Timeout);
        return $"{alias}.PSPNR IN (SELECT k.PSPNR FROM {keyTable} k)";

        // Tekst: PSPNR bez zer i z zerami do długości kolumny (np. CHAR(8) – 00000101); dłuższe niż kolumna – pominięte (nie zmieszczą się).
        static string Text(int length)
        {
            var pad = length is >= 1 and <= 20 ? length : 20;
            var fits = length > 0 ? $"WHERE LEN(k.Value) <= {length}" : "";
            return $"SELECT DISTINCT k.Value FROM #pspnr p CROSS APPLY (VALUES (CAST(p.PSPNR AS VARCHAR(20))), " +
                   $"(RIGHT(REPLICATE('0', 20) + CAST(p.PSPNR AS VARCHAR(20)), {pad}))) k(Value) {fits}";
        }
    }

    /// <summary>Krok zapytania sql/pzlprod/produkcja.sql (znacznik „-- @krok nazwa”) z nazwami widoków PZLPROD.</summary>
    private string Step(string name) =>
        _steps.Value.TryGetValue(name, out var sql) ? sql : throw new InvalidOperationException($"Brak kroku {name} w PzlEv.PzlProd.produkcja.sql");

    /// <summary>Kroki zapytania z pliku sql/pzlprod/produkcja.sql z nazwami widoków PZLPROD (schemat z konfiguracji).</summary>
    private readonly Lazy<IReadOnlyDictionary<string, string>> _steps = new(() =>
    {
        using var stream = typeof(SqlPzlProdSource).Assembly.GetManifestResourceStream("PzlEv.PzlProd.produkcja.sql")
            ?? throw new InvalidOperationException("Brak wbudowanego zapytania PzlEv.PzlProd.produkcja.sql");
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd()
            .Replace("$(vAHDD_PL_CPI)", db.Table("vAHDD_PL_CPI"))
            .Replace("$(vAHDD)", db.Table("vAHDD"))
            .Replace("$(vAPD)", db.Table("vAPD"));
        var steps = new Dictionary<string, string>(StringComparer.Ordinal);
        const string marker = "-- @krok ";
        foreach (var part in text.Replace("\r\n", "\n").Split("\n" + marker).Skip(1))
        {
            var newline = part.IndexOf('\n');
            steps[part[..newline].Trim()] = part[(newline + 1)..].Trim();
        }
        return steps;
    });

    private sealed class HoursRow
    {
        public string Pspnr { get; set; } = "";
        public string? VirtualCode { get; set; }
        public DateTime? ActualStart { get; set; }
        public DateTime? ActualFinish { get; set; }
        public decimal? AcHours { get; set; }
        public decimal? BacHours { get; set; }
        public decimal? EvHours { get; set; }
        public decimal? EtcHours { get; set; }
        public DateTime? PlanStart { get; set; }
        public DateTime? PlanFinish { get; set; }
    }

    private sealed class MaterialRow
    {
        public string Pspnr { get; set; } = "";
        public decimal? Delivered { get; set; }
        public decimal? Value { get; set; }
        public decimal? Fee { get; set; }
        public int? Parts { get; set; }
        public int? PartsDelivered { get; set; }
        public int? NextDeliveryYear { get; set; }
    }

    private static string T(string? value) => value?.Trim() ?? "";

    private sealed class ElementRow
    {
        public string? Pspnr { get; set; }
        public string? Parent { get; set; }
        public int? Level { get; set; }
        public string? WbsElement { get; set; }
        public string? ProjOrg { get; set; }
        public string? Project { get; set; }
        public string? ProjectName { get; set; }
        public string? Name { get; set; }
        public string? GroupDescription { get; set; }
        public string? ProfitCenter { get; set; }
        public string? CategoryGroup { get; set; }
        public string? Category { get; set; }
        public string? ActiveFlag { get; set; }
        public string? DeletionFlag { get; set; }
    }

    private sealed class GroupRow
    {
        public string? Project { get; set; }
        public string? Grouping { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string? CategoryGroup { get; set; }
        public string? Info { get; set; }
    }

    private sealed class FlagRow
    {
        public string Column { get; set; } = "";
        public string? Value { get; set; }
        public int Rows { get; set; }
    }
}
