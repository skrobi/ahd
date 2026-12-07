using System.Globalization;
using PzlEv.Shared.Models.Sources;

namespace PzlEv.Modules.Import.Data;

/// <summary>
/// Zestawienie ACTUALS pliku (CAN_ActualsBalance) liczone w trakcie zapisu wierszy do CAN_Row – bez ponownego czytania
/// wierszy z bazy (migracja 065: procedura CAN_BuildActualsBalance czytała 385 tys. wierszy pliku ok. 4 s, a pierwsze
/// zapytanie po imporcie czekało jeszcze na odświeżenie statystyk CAN_Row). Wynik jak procedury (wzorzec, test
/// ActualsBalanceTests): grupy po Project definition, WBS, Cost element, Partner obj. class, Partner object, roku, okresie
/// i trzech walutach; nazwa – MAX, kwoty i ilość – SUM (NULL, gdy wszystkie puste; tylko pola liczbowe), Rows – liczba
/// wierszy, LastCreatedOn – MAX. Teksty porównywane jak w bazie: bez spacji końcowych, wielkość liter i akcenty według
/// sortowania (collation) bazy.
/// </summary>
internal sealed class ActualsBalanceBuilder
{
    private static readonly string[] TextFields =
        ["ProjectDefinition", "WbsElement", "CostElement", "PartnerObjectClass", "PartnerObject", "ObjectCurrency", "ReportCurrency", "TransactionCurrency"];

    private static readonly string[] AmountFields = ["ValueObjCrcy", "ValueRepCur", "ValueTranCurr", "TotalQuantity"];

    /// <summary>Kolumny zapisu wsadowego do CAN_ActualsBalance (kolejność wartości z Rows).</summary>
    public static readonly IReadOnlyList<(string Name, Type Type)> Columns =
    [
        ("FileId", typeof(long)), ("ProjectDefinition", typeof(string)), ("WbsElement", typeof(string)), ("CostElement", typeof(string)),
        ("CostElementName", typeof(string)), ("PartnerObjectClass", typeof(string)), ("PartnerObject", typeof(string)), ("FiscalYear", typeof(int)),
        ("Period", typeof(int)), ("ObjectCurrency", typeof(string)), ("ReportCurrency", typeof(string)), ("TransactionCurrency", typeof(string)),
        ("ValueObjCrcy", typeof(decimal)), ("ValueRepCur", typeof(decimal)), ("ValueTranCurr", typeof(decimal)), ("TotalQuantity", typeof(decimal)),
        ("Rows", typeof(int)), ("LastCreatedOn", typeof(DateTime)),
    ];

    private readonly (int Index, ParserField Field)?[] _texts;
    private readonly (int Index, ParserField Field)?[] _amounts;
    private readonly (int Index, ParserField Field)? _name, _year, _period, _created;
    private readonly TextComparer _comparer;
    private readonly Dictionary<GroupKey, Group> _groups;

    public ActualsBalanceBuilder(IReadOnlyList<ParserField> fields, string? collation)
    {
        (int, ParserField)? Find(string name) =>
            fields.Select((f, i) => (Index: i, Field: f)).FirstOrDefault(x => string.Equals(x.Field.Field, name, StringComparison.OrdinalIgnoreCase)) is { Field: not null } found
                ? found
                : null;
        _texts = TextFields.Select(Find).ToArray();
        // Kwoty i ilość – tylko pola liczbowe (w procedurze: tylko sloty N).
        _amounts = AmountFields.Select(Find).Select(f => f is { } x && x.Item2.Type == FieldTypes.Decimal ? f : null).ToArray();
        _name = Find("CostElementName");
        _year = Find("FiscalYear");
        _period = Find("Period");
        _created = Find("CreatedOn");
        _comparer = new TextComparer(collation);
        _groups = new Dictionary<GroupKey, Group>(new GroupKeyComparer(_comparer));
    }

    public int Count => _groups.Count;

    /// <summary>Wiersz pliku (wartości w kolejności pól danych kanonicznych).</summary>
    public void Add(object?[] values)
    {
        var texts = new string?[_texts.Length];
        for (var i = 0; i < _texts.Length; i++)
            texts[i] = _texts[i] is { } f ? Text(values[f.Index]) : null;
        var key = new GroupKey(texts, _year is { } y ? Integer(values[y.Index]) : null, _period is { } p ? Integer(values[p.Index]) : null);
        if (!_groups.TryGetValue(key, out var group))
            _groups.Add(key, group = new Group(AmountFields.Length));
        group.Rows++;
        if (_name is { } n && Text(values[n.Index]) is { } name && (group.Name is null || _comparer.Compare(name, group.Name) > 0))
            group.Name = name;
        for (var i = 0; i < _amounts.Length; i++)
            if (_amounts[i] is { } a && values[a.Index] is decimal amount)
                group.Sums[i] = (group.Sums[i] ?? 0m) + amount;
        if (_created is { } c && Date(values[c.Index]) is { } created && (group.Created is null || created > group.Created))
            group.Created = created;
    }

    /// <summary>Wiersze zestawienia pliku do zapisu (kolejność Columns).</summary>
    public IEnumerable<object?[]> Rows(long fileId) =>
        _groups.Select(g => (object?[])
        [
            fileId, g.Key.Texts[0], g.Key.Texts[1], g.Key.Texts[2], g.Value.Name, g.Key.Texts[3], g.Key.Texts[4], g.Key.Year, g.Key.Period,
            g.Key.Texts[5], g.Key.Texts[6], g.Key.Texts[7], g.Value.Sums[0], g.Value.Sums[1], g.Value.Sums[2], g.Value.Sums[3], g.Value.Rows,
            g.Value.Created,
        ]);

    /// <summary>Wartość jako tekst – jak CAST(slot AS NVARCHAR(400)).</summary>
    private static string? Text(object? value) => value switch
    {
        null => null,
        string s => s,
        decimal d => d.ToString("F8", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    /// <summary>Liczba całkowita – jak TRY_CONVERT(INT, slot).</summary>
    private static int? Integer(object? value) => value switch
    {
        int i => i,
        long l when l is >= int.MinValue and <= int.MaxValue => (int)l,
        decimal d when Math.Truncate(d) is var t && t >= int.MinValue && t <= int.MaxValue => (int)t,
        string s when int.TryParse(s.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i) => i,
        _ => null,
    };

    /// <summary>Data – jak TRY_CONVERT(DATE, slot).</summary>
    private static DateTime? Date(object? value) => value switch
    {
        DateTime d => d.Date,
        string s when DateTime.TryParse(s.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) => d.Date,
        _ => null,
    };

    private sealed record GroupKey(string?[] Texts, int? Year, int? Period);

    private sealed class Group(int amounts)
    {
        public int Rows;
        public string? Name;
        public readonly decimal?[] Sums = new decimal?[amounts];
        public DateTime? Created;
    }

    private sealed class GroupKeyComparer(TextComparer texts) : IEqualityComparer<GroupKey>
    {
        public bool Equals(GroupKey? x, GroupKey? y)
        {
            if (x is null || y is null)
                return ReferenceEquals(x, y);
            if (x.Year != y.Year || x.Period != y.Period)
                return false;
            for (var i = 0; i < x.Texts.Length; i++)
                if (!texts.Equals(x.Texts[i], y.Texts[i]))
                    return false;
            return true;
        }

        public int GetHashCode(GroupKey key)
        {
            var hash = new HashCode();
            hash.Add(key.Year);
            hash.Add(key.Period);
            foreach (var text in key.Texts)
                hash.Add(texts.GetHashCode(text));
            return hash.ToHashCode();
        }
    }

    /// <summary>
    /// Porównanie tekstów jak w bazie: spacje końcowe pomijane (zawsze w SQL Server), wielkość liter – według sortowania
    /// bazy (_CS – rozróżniana, inaczej nie), akcenty – _AI pomijane; sortowanie binarne (_BIN) – porządkowe. NULL ≠ tekst.
    /// </summary>
    private sealed class TextComparer : IEqualityComparer<string?>, IComparer<string?>
    {
        private readonly CompareInfo? _culture;
        private readonly CompareOptions _options;

        public TextComparer(string? collation)
        {
            var name = collation ?? "";
            if (name.Contains("_BIN", StringComparison.OrdinalIgnoreCase))
                return;
            _culture = CultureInfo.InvariantCulture.CompareInfo;
            _options = CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth;
            if (!name.Contains("_CS", StringComparison.OrdinalIgnoreCase))
                _options |= CompareOptions.IgnoreCase;
            if (name.Contains("_AI", StringComparison.OrdinalIgnoreCase))
                _options |= CompareOptions.IgnoreNonSpace;
        }

        public int Compare(string? x, string? y)
        {
            if (x is null || y is null)
                return x is null ? (y is null ? 0 : -1) : 1;
            var (a, b) = (x.TrimEnd(' '), y.TrimEnd(' '));
            return _culture is null ? string.CompareOrdinal(a, b) : _culture.Compare(a, b, _options);
        }

        public bool Equals(string? x, string? y) => Compare(x, y) == 0;

        public int GetHashCode(string? text) =>
            text is null ? 0 : _culture is null ? StringComparer.Ordinal.GetHashCode(text.TrimEnd(' ')) : _culture.GetHashCode(text.TrimEnd(' '), _options);
    }
}
