namespace PzlEv.Shared.Models.Dictionaries;

// Kontrakty mostka ekranów webowych słowników (DictionaryApi; docs/architektura.md, rozdz. 5.4) – ekran Słowniki
// (słowniki globalne) i zakładki „Słowniki programu” / „Konfiguracja” ekranu programu. Project – kod programu
// (słowniki programu); null – słowniki globalne. Typy TypeScript: app/web/src/bridge/contracts/dictionaries.ts.

/// <summary>Lista słowników ekranu.</summary>
public sealed record DictionaryListRequest(string? Project = null);

/// <summary>Słownik ekranu (Dictionary – kod słownika).</summary>
public sealed record DictionaryRequest(string Dictionary, string? Project = null);

/// <summary>
/// Pozycja listy: liczba wierszy, ostatnia zmiana (null – nieznana), grupa (global; programu: dictionaries albo
/// configuration), akcje szczególne słownika (hr – „Dodaj z HR”, actuals – „Uzupełnij z ACTUALS”, formulas – „Formuły narzutów”).
/// </summary>
public sealed record DictionaryListItem(string Code, string Name, string Description, int Rows, string? LastChange, string Group, IReadOnlyList<string> Actions);

/// <summary>Słownik do otwarcia z filtrem tabeli („Popraw w aplikacji” przy wyniku kontroli przebiegu) – Dictionaries.TakeOpen.</summary>
public sealed record DictionaryOpen(string Dictionary, string? Filter);

/// <summary>
/// Kolumna słownika: typ, klucz, wymagana, lista wyboru, słownik powiązany (klucz w Lookups tabeli), opis jak w komentarzu Excela,
/// kolumna, od której zależy lista wyboru (LookupBy – pozycje pod kluczem DictColumn.DependentKey).
/// </summary>
public sealed record DictionaryColumnView(string Name, ColumnType Type, bool Key, bool Required, IReadOnlyList<string>? Choices, string? Lookup, string Note,
    string? LookupBy = null);

/// <summary>
/// Wiersz tabeli: komórki jako tekst do edycji (jak tabela WPF – wartość do wyświetlenia), Inherited – pozycja słownika
/// globalnego w słowniku programu (Cost Category), Problems – problemy komórek sprawdzone od razu (DictionaryCells.Check).
/// </summary>
public sealed record DictionaryRowView(long? RowId, int? Version, IReadOnlyList<string?> Cells, bool Inherited, IReadOnlyList<DictionaryCellProblem> Problems);

/// <summary>Problem komórki: indeks kolumny, poziom (error / warning), opis.</summary>
public sealed record DictionaryCellProblem(int Column, string Level, string Message);

/// <summary>Tabela słownika: opis, kolumny, wiersze i wartości słowników powiązanych (kod → pozycje).</summary>
public sealed record DictionaryTableView(
    string Code,
    string? Project,
    string Name,
    string Description,
    IReadOnlyList<DictionaryColumnView> Columns,
    IReadOnlyList<DictionaryRowView> Rows,
    IReadOnlyDictionary<string, IReadOnlyList<LookupOption>> Lookups,
    DateTimeOffset ReadAt);

/// <summary>Wpis do komórki (kolumna, tekst wpisany albo wklejony).</summary>
public sealed record DictionaryCellInput(int Column, string? Text);

public sealed record DictionaryCheckRequest(string Dictionary, IReadOnlyList<DictionaryCellInput> Cells, string? Project = null);

/// <summary>Wartość do zapisania w komórce (opis z listy zamieniony na wartość, np. USRID) i jej problem (null – brak).</summary>
public sealed record DictionaryCellResult(string? Value, string? Level, string? Message);

/// <summary>Wiersz do zapisu: RowId / Version wersji, na której pracuje użytkownik (null – nowy), komórki w kolejności kolumn.</summary>
public sealed record DictionaryRowInput(long? RowId, int? Version, IReadOnlyList<string?> Cells);

/// <summary>
/// Zapis stanu słownika (DictionaryService.Save): Rows – wiersze po edycji (bez niezmienionych pozycji dziedziczonych;
/// zmieniona pozycja dziedziczona – bez RowId), Removed – usunięte wiersze, ConfirmWarnings – zapis mimo ostrzeżeń.
/// </summary>
public sealed record DictionarySaveRequest(string Dictionary, IReadOnlyList<DictionaryRowInput> Rows, IReadOnlyList<DictionaryRowInput> Removed,
    bool ConfirmWarnings, string? Project = null);

/// <summary>Problem walidacji: poziom, opis, miejsce; Row – indeks wiersza w zapisanym zestawie (Rows żądania), gdy dotyczy wiersza.</summary>
public sealed record DictionaryIssueView(string Level, string Message, string? Element, int? Row);

/// <summary>Wynik zapisu; Table – słownik ponownie wczytany po zapisie (Saved, NoChanges), inaczej null.</summary>
public sealed record DictionarySaveResult(SaveStatus Status, string Message, IReadOnlyList<DictionaryIssueView> Issues, DictionaryTableView? Table);

public sealed record DictionaryHistoryRequest(string Dictionary, long RowId, string? Project = null);

/// <summary>Wersja wiersza (od najnowszej): kiedy, kto, wartości, uwaga (bieżąca / zastąpiona / usunięta).</summary>
public sealed record DictionaryHistoryItem(string When, string Who, string Values, string Note);

/// <summary>Wynik operacji na pliku (pobranie do Excela, okno specjalne): wykonano, komunikat, ścieżka pliku.</summary>
public sealed record DictionaryActionResult(bool Done, string Message, string? Path = null);

/// <summary>
/// Podgląd zastąpienia zawartości słownika (plik Excel, HR, ACTUALS): różnice (pierwsze pozycje każdego rodzaju), problemy
/// (ERROR przed WARNING, pierwsze), Token – do zatwierdzenia (Dictionaries.ApplyFile; null – nie ma czego zapisać).
/// Read = false – nic nie wczytano (anulowano wybór pliku).
/// </summary>
public sealed record DictionaryPreviewView(
    bool Read,
    string Message,
    string? Token,
    string? Source,
    int Added,
    int Changed,
    int Removed,
    IReadOnlyList<string> Lines,
    IReadOnlyList<DictionaryIssueView> Issues,
    int IssueCount,
    bool HasErrors,
    bool HasChanges);

public sealed record DictionaryTokenRequest(string Token);

/// <summary>Szukanie pracowników PZLHRPROD („Dodaj z HR”).</summary>
public sealed record PersonSearchRequest(string Text);

/// <summary>Available = false – brak połączenia z PZLHRPROD (Message – co zrobić).</summary>
public sealed record PersonSearchResult(bool Available, string? Message, IReadOnlyList<PersonCandidate> Persons);

/// <summary>Pracownik: USRID, imię i nazwisko, szczegóły (PERNR, e-mail, dział), Blocked – dlaczego nie można dodać (null – można).</summary>
public sealed record PersonCandidate(string Usrid, string Name, string Details, string? Blocked);

/// <summary>Osoby wybrane do dodania do słownika Osoby (USRID).</summary>
public sealed record PersonAddRequest(IReadOnlyList<string> Usrids);
