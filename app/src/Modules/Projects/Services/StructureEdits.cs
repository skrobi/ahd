using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Mapping;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Edycja w tabeli struktury projektu (docs/performance-objectives.md, rozdz. 4.2): kolumny, które wolno zmieniać
/// w danym wierszu, i zmiana wiersza słownika projektu, do którego należy komórka. Kolumny zablokowane – Locked
/// (lista do uzupełnienia, gdy zostanie ustalone, czego nie wolno zmieniać).
/// </summary>
public static class StructureEdits
{
    public const string Name = "Name";
    public const string P1s = "P1s";
    public const string Wp = "Wp";
    public const string Cam = "Cam";
    public const string CostCategory = "CostCategory";
    public const string BacHours = "BacHours";
    public const string BacMaterial = "BacMaterial";
    public const string Bac = "Bac";
    public const string Start = "Start";
    public const string Finish = "Finish";
    public const string ActualStart = "ActualStart";
    public const string ActualFinish = "ActualFinish";
    public const string ForecastStart = "ForecastStart";
    public const string ForecastFinish = "ForecastFinish";
    public const string EtcHours = "EtcHours";
    public const string MaterialEtc = "MaterialEtc";
    public const string Mpk = "Mpk";
    public const string CamHours = "CamHours";
    public const string CamMaterials = "CamMaterials";
    public const string CamOther = "CamOther";
    public const string OtherEtc = "OtherEtc";
    public const string CamMaterialOverhead = "CamMaterialOverhead";
    public const string MaterialOverheadEtc = "MaterialOverheadEtc";

    /// <summary>Kolumny, których nie wolno edytować w tabeli (zmiana tylko przez słowniki projektu).</summary>
    public static readonly IReadOnlySet<string> Locked = new HashSet<string>();

    /// <summary>Kolumny słownika „WP i CAM” (klucz – kod P1S wiersza).</summary>
    public static readonly IReadOnlyList<string> WpCamColumns = [Wp, Cam, CostCategory, Mpk, CamHours, CamMaterials, CamMaterialOverhead, CamOther];

    /// <summary>Kolumny CAM-ów rodzajów kosztu (godziny, materiały, narzut materiałowy, inne koszty; puste – CAM WP).</summary>
    public static readonly IReadOnlyList<string> KindCams = [CamHours, CamMaterials, CamMaterialOverhead, CamOther];

    /// <summary>
    /// Kolumny słownika „Harmonogram i budżet” (klucz – WP wiersza); Actual Start / Finish – nadpisanie dat rzeczywistych
    /// z produkcji (pusta komórka – data z raportu produkcyjnego).
    /// </summary>
    public static readonly IReadOnlyList<string> ScheduleColumns =
        [BacHours, BacMaterial, Bac, Start, Finish, ActualStart, ActualFinish, ForecastStart, ForecastFinish, EtcHours, MaterialEtc, MaterialOverheadEtc, OtherEtc];

    /// <summary>Kolumny z wartością z produkcji, którą wpis w „Harmonogram i budżet” nadpisuje (pusta komórka – produkcja).</summary>
    public static readonly IReadOnlySet<string> ProductionOverrides = new HashSet<string> { ActualStart, ActualFinish, EtcHours, MaterialEtc };

    /// <summary>
    /// Czy komórkę można zmienić: nazwa i Legacy WBS – węzeł nakładki; WP, CAM, Cost Category – wiersz z kluczem WP bez
    /// innego WP na ścieżce (CanHaveWp);
    /// budżet i daty – wiersz z własnym WP albo z jednym WP w poddrzewie (StructureRow.BudgetWp); kod P1S – węzeł nakładki
    /// (element CES – Legacy WBS, węzeł wirtualny – kod wydzielenia ELEMENT_P1S.NAZWA.CPLGR).
    /// </summary>
    public static bool CanEdit(StructureRow row, string column)
    {
        if (Locked.Contains(column))
            return false;
        return column switch
        {
            Name => row.Kind == GridRowKind.Objective,
            P1s => row.Kind == GridRowKind.Objective,   // węzeł wirtualny – kod wydzielenia ELEMENT_P1S.NAZWA.CPLGR
            Wp or Cam or CostCategory or Mpk or CamHours or CamMaterials or CamMaterialOverhead or CamOther => CanHaveWp(row),
            _ when ScheduleColumns.Contains(column) => row.BudgetWp is not null,
            _ => false,
        };
    }

    /// <summary>
    /// Budżet i daty wiersza, w którym WP jest właśnie zaznaczany (wklejenie WP z budżetem za jednym razem): wiersz
    /// z kodem P1S bez własnego WP – po zapisie budżet i daty wiersza to jego własny WP.
    /// </summary>
    public static bool CanEditWithNewWp(StructureRow row, string column) =>
        !Locked.Contains(column) && ScheduleColumns.Contains(column) && row.Wp is null && CanHaveWp(row);

    /// <summary>
    /// WP na każdym poziomie (docs/performance-objectives.md, rozdz. 4.1): wiersz z kluczem WP (kod P1S albo numer
    /// wirtualny węzła) może mieć WP, gdy na jego ścieżce nie ma innego WP – ani u przodka (WP nadrzędny obejmuje
    /// poddrzewo), ani w poddrzewie. Wiersz z własnym WP – zawsze (zmiana CAM, odznaczenie). Wiersz z tym samym kodem P1S co
    /// przodek (SameCodeAs) – nie: kod to jeden WP, zaznacza się go w najwyższym wierszu z tym kodem.
    /// </summary>
    public static bool CanHaveWp(StructureRow row) =>
        row.WpKey is not null && (row.Wp is not null || (row.InheritedWp is null && row.Wps.Count == 0 && row.SameCodeAs is null));

    /// <summary>Powód, dla którego wiersz nie może mieć WP (podpowiedź / komunikat); null – może.</summary>
    public static string? WpBlocked(StructureRow row) =>
        CanHaveWp(row) ? null
        : row.WpKey is null ? "Nowy węzeł – zapisz strukturę, potem zaznacz WP."
        : row.InheritedWp is not null ? $"Węzeł jest pod WP {row.InheritedWp} – WP nadrzędny obejmuje poddrzewo."
        : row.SameCodeAs is not null ? $"Ten sam kod P1S ({row.WpKey}) co węzeł nadrzędny „{row.SameCodeAs}” – WP zaznacz w nim (kod P1S to jeden WP)."
        : $"W poddrzewie jest WP ({string.Join(", ", row.Wps.Take(3))}{(row.Wps.Count > 3 ? "…" : "")}) – jeden WP na ścieżce drzewa.";

    /// <summary>Nazwa kolumny słownika dla kolumny tabeli.</summary>
    public static string DictionaryColumn(string column) => column switch
    {
        Wp => "WP",
        Cam => "CAM",
        CostCategory => "Cost Category",
        BacHours => "BAC HOURS",
        BacMaterial => "BAC MATERIAL",
        Bac => "BAC",
        Start => "Baseline Start",
        Finish => "Baseline Koniec",
        ActualStart => "Actual Start",
        ActualFinish => "Actual Koniec",
        ForecastStart => "Forecast Start",
        ForecastFinish => "Forecast Koniec",
        EtcHours => "ETC HOURS",
        MaterialEtc => "ETC MATERIAL",
        OtherEtc => "ETC OTHER",
        MaterialOverheadEtc => ProjectDictionaries.EtcMaterialOverheadColumn,
        Mpk => "MPK",
        CamHours => ProjectDictionaries.CamHoursColumn,
        CamMaterials => ProjectDictionaries.CamMaterialsColumn,
        CamOther => ProjectDictionaries.CamOtherColumn,
        CamMaterialOverhead => ProjectDictionaries.CamMaterialOverheadColumn,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, null),
    };

    /// <summary>
    /// „WP i CAM” po zmianie w wierszu elementu P1S. WP to znacznik (Wp = "true" / "false"): zaznaczenie – element jest
    /// pakietem pracy, który ma mieć koszty i budżet (kod WP = kod elementu; dotychczasowy kod WP zostaje); odznaczenie –
    /// przypisanie usuwane (WP, CAM, Cost Category). Wybór CAM w wierszu bez WP zaznacza WP. Zwraca stan do zapisu
    /// (DictionaryService.Save).
    /// </summary>
    public static (List<DictRow> Working, List<DictRow> Removed) WpCam(IReadOnlyList<DictRow> rows, string element, IReadOnlyDictionary<string, string?> changes)
    {
        var index = rows.ToList().FindIndex(r => MappingKeys.Key(r["Element P1S"]) == MappingKeys.Key(element));
        var existingWp = index >= 0 ? rows[index]["WP"] : null;
        var values = new Dictionary<string, string?>();
        var cleared = changes.TryGetValue(Wp, out var flag) && !IsChecked(flag);
        if (cleared)
        {
            values[Wp] = null;
            values[Cam] = null;
            values[CostCategory] = null;
            values[Mpk] = null;
            foreach (var column in KindCams)
                values[column] = null;
        }
        else
        {
            if (changes.TryGetValue(Cam, out var cam))
                values[Cam] = cam;
            if (changes.TryGetValue(CostCategory, out var category))
                values[CostCategory] = category;
            if (changes.TryGetValue(Mpk, out var mpk))
                values[Mpk] = mpk;
            foreach (var column in KindCams)
            {
                if (changes.TryGetValue(column, out var kindCam))
                    values[column] = kindCam;
            }
            if (IsChecked(flag) || values.Count > 0)
                values[Wp] = existingWp ?? element;
        }
        return Change(rows, r => MappingKeys.Key(r["Element P1S"]) == MappingKeys.Key(element), "Element P1S", element, WpCamColumns, values);
    }

    /// <summary>Wartość znacznika WP z tabeli (checkbox): "true" / "tak" / "1" – zaznaczony.</summary>
    public static bool IsChecked(string? value) =>
        value is not null && (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("tak", StringComparison.OrdinalIgnoreCase) || value == "1");

    /// <summary>„Harmonogram i budżet” po zmianie budżetu lub dat WP (wszystkie puste – wiersz usunięty).</summary>
    public static (List<DictRow> Working, List<DictRow> Removed) Schedule(IReadOnlyList<DictRow> rows, string wp, IReadOnlyDictionary<string, string?> changes) =>
        Change(rows, r => string.Equals(r["WP"], wp, StringComparison.OrdinalIgnoreCase), "WP", wp, ScheduleColumns, changes);

    /// <summary>
    /// Harmonogram po zmianie WP elementu: WP, którego nie ma już w „WP i CAM”, przekazuje budżet nowemu WP (gdy ten
    /// go nie ma), a w pozostałych przypadkach jego wiersz jest usuwany – inaczej harmonogram miałby WP spoza słownika.
    /// </summary>
    public static (List<DictRow> Working, List<DictRow> Removed) ScheduleAfterWpChange(IReadOnlyList<DictRow> rows, string oldWp, string? newWp)
    {
        var working = rows.ToList();
        var removed = new List<DictRow>();
        var index = working.FindIndex(r => string.Equals(r["WP"], oldWp, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return (working, removed);
        var old = working[index];
        if (newWp is not null && !working.Any(r => string.Equals(r["WP"], newWp, StringComparison.OrdinalIgnoreCase)))
        {
            var values = old.Values.ToDictionary(p => p.Key, p => p.Value);
            values["WP"] = newWp;
            working[index] = old with { Values = values };
        }
        else
        {
            working.RemoveAt(index);
            removed.Add(old);
        }
        return (working, removed);
    }

    private static (List<DictRow> Working, List<DictRow> Removed) Change(IReadOnlyList<DictRow> rows, Func<DictRow, bool> isRow, string keyColumn, string key,
        IReadOnlyList<string> columns, IReadOnlyDictionary<string, string?> changes)
    {
        var working = rows.ToList();
        var removed = new List<DictRow>();
        var index = working.FindIndex(r => isRow(r));
        var values = index >= 0 ? working[index].Values.ToDictionary(p => p.Key, p => p.Value) : new Dictionary<string, string?> { [keyColumn] = key };
        foreach (var column in columns)
        {
            if (changes.TryGetValue(column, out var value))
                values[DictionaryColumn(column)] = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        var empty = columns.All(c => values.GetValueOrDefault(DictionaryColumn(c)) is null);
        if (index >= 0)
        {
            if (empty)
            {
                removed.Add(working[index]);
                working.RemoveAt(index);
            }
            else
                working[index] = working[index] with { Values = values };
        }
        else if (!empty)
            working.Add(new DictRow(null, null, values));
        return (working, removed);
    }
}
