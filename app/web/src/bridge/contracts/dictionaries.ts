// Słowniki – tabela słownika ekranu Słowniki (słowniki globalne) i zakładek „Słowniki programu” / „Konfiguracja” ekranu programu:
// app/src/Shared/Models/Dictionaries/DictionaryWeb.cs, Shared/Utils/Dictionaries/DictionaryApi.cs (wspólne), Modules/MasterData/Services/
// MasterDataApi.cs (HR, ACTUALS, formuły narzutów, struktura P1S), Modules/Projects/Services/ProjectDictionaryScope.cs (konfiguracja).
// project – kod programu (słowniki programu); bez project – słowniki globalne.
import type { LookupOption } from './structure';

export type DictionaryGroup = 'global' | 'dictionaries' | 'configuration';
export type DictionaryAction = 'hr' | 'actuals' | 'formulas' | 'source';

export type DictionaryListItem = {
  code: string;
  name: string;
  description: string;
  rows: number;
  lastChange: string | null;
  group: DictionaryGroup;
  actions: DictionaryAction[];
};

export type ColumnType = 'text' | 'integer' | 'decimal' | 'date' | 'boolean' | 'choice';

export type DictionaryColumn = {
  name: string;
  type: ColumnType;
  key: boolean;
  required: boolean;
  choices: string[] | null;
  /** Kod słownika powiązanego – klucz w lookups tabeli (zapisywana wartość, wyświetlany opis). */
  lookup: string | null;
  /** Opis kolumny jak komentarz nagłówka w Excelu. */
  note: string;
  /** Kolumna wiersza, od której zależy lista wyboru (np. „Wartość” według „Parametr”) – pozycje pod kluczem dependentKey(lookup, wartość). */
  lookupBy?: string | null;
};

/** Klucz pozycji listy zależnej w lookups tabeli (C#: DictColumn.DependentKey). */
export const dependentKey = (lookup: string, value: string) => `${lookup}|${value}`;

export type ProblemLevel = 'error' | 'warning';
export type CellProblem = { column: number; level: ProblemLevel; message: string };

export type DictionaryRow = {
  rowId: number | null;
  version: number | null;
  cells: (string | null)[];
  /** Pozycja słownika globalnego w słowniku programu (Cost Category). */
  inherited: boolean;
  problems: CellProblem[];
};

export type DictionaryTable = {
  code: string;
  project: string | null;
  name: string;
  description: string;
  columns: DictionaryColumn[];
  rows: DictionaryRow[];
  lookups: Record<string, LookupOption[]>;
  readAt: string;
};

export type CellResult = { value: string | null; level: ProblemLevel | null; message: string | null };

export type RowInput = { rowId: number | null; version: number | null; cells: (string | null)[] };

export type SaveStatus = 'saved' | 'noChanges' | 'rejected' | 'needsConfirmation' | 'conflict';

/** row – indeks wiersza w zapisanym zestawie (rows żądania), gdy problem dotyczy wiersza. */
export type DictionaryIssue = { level: ProblemLevel; message: string; element: string | null; row: number | null };

export type SaveResult = { status: SaveStatus; message: string; issues: DictionaryIssue[]; table: DictionaryTable | null };

export type HistoryItem = { when: string; who: string; values: string; note: string };

export type DictionaryActionResult = { done: boolean; message: string; path: string | null };

/** Podgląd zastąpienia zawartości słownika (plik, HR, ACTUALS); token – do zatwierdzenia (null – nie ma czego zapisać). */
export type DictionaryPreview = {
  read: boolean;
  message: string;
  token: string | null;
  source: string | null;
  added: number;
  changed: number;
  removed: number;
  lines: string[];
  issues: DictionaryIssue[];
  issueCount: number;
  hasErrors: boolean;
  hasChanges: boolean;
};

export type DictionaryOpen = { dictionary: string; filter: string | null };

export type PersonCandidate = { usrid: string; name: string; details: string; blocked: string | null };
export type PersonSearchResult = { available: boolean; message: string | null; persons: PersonCandidate[] };

/** Definicja źródła programu (Administracja) – zakładka Konfiguracja, tylko odczyt. */

/** Klocek formuły w zapisie słownika: „base”, „p:<id>” – narzut puli, „r:<id>” – wskaźnik puli, + - * / ( ). */
export type CasToken = string;
export type CasPool = { id: number; name: string; isFccom: boolean };
export type CasCell = { pool: number; tokens: CasToken[]; readable: string; problem: string | null };
export type CasGroup = { id: number; name: string; description: string; cells: CasCell[] };
export type CasFormulas = { pools: CasPool[]; groups: CasGroup[]; message: string };
/** tokens null – pula nienaliczana w grupie. */
export type CasChange = { group: number; pool: number; tokens: CasToken[] | null };
export type CasSaveResult = { status: SaveStatus; message: string; formulas: CasFormulas | null };

export type P1sNode = { title: string; greyed: boolean; children: P1sNode[] };
export type P1sTree = { available: boolean; message: string; tree: P1sNode[] };

type Scoped<T> = T & { project?: string | null };

export type DictionariesMethods = {
  'Dictionaries.List': { params: Scoped<{}>; result: DictionaryListItem[] };
  'Dictionaries.Get': { params: Scoped<{ dictionary: string }>; result: DictionaryTable };
  /** Słownik z filtrem do otwarcia („Popraw w aplikacji”) – odbiór zgłoszenia (null – brak). */
  'Dictionaries.TakeOpen': { params: void; result: DictionaryOpen | null };
  /** Wpis do komórek: wartość do zapisania (opis z listy → wartość) i problem komórki. */
  'Dictionaries.CheckCells': { params: Scoped<{ dictionary: string; cells: Array<{ column: number; text: string | null }> }>; result: CellResult[] };
  'Dictionaries.Save': { params: Scoped<{ dictionary: string; rows: RowInput[]; removed: RowInput[]; confirmWarnings: boolean }>; result: SaveResult };
  'Dictionaries.History': { params: Scoped<{ dictionary: string; rowId: number }>; result: HistoryItem[] };
  /** Pobranie do Excela – okno zapisu pliku otwiera C# (słowniki programu: wszystkie w jednym skoroszycie). */
  'Dictionaries.Export': { params: Scoped<{ dictionary: string }>; result: DictionaryActionResult };
  /** Wczytanie z Excela – okno wyboru pliku otwiera C#; podgląd różnic. */
  'Dictionaries.ReadFile': { params: Scoped<{ dictionary: string }>; result: DictionaryPreview };
  'Dictionaries.ApplyFile': { params: { token: string }; result: SaveResult };
  'Dictionaries.DiscardFile': { params: { token: string }; result: boolean };
  // Ekran Słowniki (słowniki globalne)
  'Dictionaries.SearchPersons': { params: { text: string }; result: PersonSearchResult };
  'Dictionaries.AddPersons': { params: { usrids: string[] }; result: DictionaryPreview };
  'Dictionaries.FillFromActuals': { params: { dictionary: string }; result: DictionaryPreview };
  // „Formuły narzutów CAS” (Modules/MasterData/Services/CasFormulasApi.cs)
  'CasFormulas.Get': { params: void; result: CasFormulas };
  /** Formuły grupy po zmianie → formuła do czytania i problem każdego pola (zapętlenia, budowa). */
  'CasFormulas.Check': { params: { formulas: Array<{ pool: number; tokens: string[] | null }> }; result: CasCell[] };
  'CasFormulas.Save': { params: { changes: CasChange[] }; result: CasSaveResult };
  // „Struktura P1S (PZLPROD)” (Modules/MasterData/Services/P1sApi.cs)
  'P1s.Get': { params: { refresh: boolean }; result: P1sTree };
  'P1s.Search': { params: { text: string }; result: string[] };
  // Ekran programu – zakładka Konfiguracja
};

export type DictionariesEvents = {
  /** Czeka słownik do otwarcia – odbiór: Dictionaries.TakeOpen. */
  'Dictionaries.Open': { dictionary: string };
};
