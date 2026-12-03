using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;

namespace PzlEv.Shared.Utils.Dictionaries;

/// <summary>
/// Słownik do edycji w tabeli: opis (kolumny), wiersze (Inherited – pozycja słownika globalnego w słowniku programu)
/// i wartości słowników powiązanych (DictColumn.Lookup → pozycje).
/// </summary>
public sealed record DictionaryTableData(
    DictionarySpec Spec,
    IReadOnlyList<(DictRow Row, bool Inherited)> Rows,
    IReadOnlyDictionary<string, IReadOnlyList<LookupOption>> Lookups);

/// <summary>
/// Zakres słowników ekranu webowego (DictionaryApi): słowniki globalne (ekran Słowniki) albo słowniki programu (ekran
/// programu – reguły programu, pozycje dziedziczone Cost Category). Zakres sprawdza parametry: nieznany słownik albo
/// program – BridgeException (InvalidParams / NotFound). Operacje jak dotychczasowe ekrany WPF (MasterDataViewModel,
/// ProjectDetailViewModel.Dictionaries) – ten sam DictionaryService.
/// </summary>
public interface IDictionaryScope
{
    IReadOnlyList<DictionaryListItem> List(string? project);

    DictionaryTableData Load(string dictionary, string? project);

    SaveOutcome Save(string dictionary, string? project, IReadOnlyList<DictRow> working, IReadOnlyList<DictRow> removed, bool confirmWarnings);

    /// <summary>Tytuł okna wyboru pliku do wczytania.</summary>
    string OpenTitle(string dictionary, string? project);

    /// <summary>Podgląd wczytania pliku (bez zapisu).</summary>
    ImportPreview ReadFile(string dictionary, string? project, string path);

    /// <summary>Zapis zatwierdzonego podglądu.</summary>
    SaveOutcome ApplyFile(string dictionary, string? project, ImportPreview preview);

    /// <summary>Tytuł okna zapisu i proponowana nazwa pliku Excel.</summary>
    (string Title, string FileName) ExportTarget(string dictionary, string? project);

    /// <summary>Zapis do Excela; zwraca komunikat dla użytkownika.</summary>
    string Export(string dictionary, string? project, string path);

    IReadOnlyList<DictionaryEntryRow> History(long rowId);
}

/// <summary>
/// Okna wyboru pliku otwierane przez C# dla ekranu webowego słowników (wątek okna – moduł): zapis i wybór pliku Excel.
/// Ekran nie dostaje okien plików ani dostępu do plików – tylko wynik.
/// </summary>
public sealed record DictionaryUi(Func<string, string, string?> SaveExcel, Func<string, string?> OpenExcel);
