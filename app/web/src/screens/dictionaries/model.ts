// Edytor słownika – logika bez Reacta (testy: model.test.ts): wiersze robocze z tabeli serwera, zmiany komórek, dodawanie i usuwanie
// wierszy, cofanie, wiersze do zapisu, filtr i sortowanie. Reguły jak DictionaryTableViewModel (WPF): wiersze dziedziczone (pozycje
// słownika globalnego w Cost Category programu) nie są usuwane, a zmienione – zapisywane jako zmiana programu (bez RowId).
// Sprawdzanie wpisu (wartość z opisu listy, problem komórki) – po stronie C# (Dictionaries.CheckCells), nie powielane tutaj.
import type { CellProblem, DictionaryColumn, DictionaryIssue, DictionaryTable, RowInput } from '../../bridge/contracts/dictionaries';
import type { LookupOption } from '../../bridge/contracts/structure';
import { normalizeText } from '../../ui/table';

export type DraftRow = {
  /** Identyfikator wiersza w edytorze (stały przy sortowaniu, filtrze, cofaniu). */
  key: string;
  rowId: number | null;
  version: number | null;
  cells: (string | null)[];
  inherited: boolean;
  /** Komórki z bazy; null – wiersz nowy (niezapisany). */
  original: (string | null)[] | null;
  problems: CellProblem[];
};

type Snapshot = { rows: DraftRow[]; removed: RowInput[] };

export type Draft = {
  code: string;
  project: string | null;
  rows: DraftRow[];
  removed: RowInput[];
  undo: Snapshot[];
  seq: number;
};

export type CellChange = { key: string; column: number; value: string | null; problem: CellProblem | null };

const UNDO_LIMIT = 100;
const sameCells = (a: (string | null)[], b: (string | null)[]) => a.length === b.length && a.every((v, i) => (v ?? '') === (b[i] ?? ''));

export function fromTable(table: DictionaryTable): Draft {
  return {
    code: table.code,
    project: table.project,
    rows: table.rows.map((r, i) => ({ key: `r${i}`, rowId: r.rowId, version: r.version, cells: [...r.cells], inherited: r.inherited, original: [...r.cells], problems: r.problems })),
    removed: [],
    undo: [],
    seq: table.rows.length,
  };
}

export const isNew = (row: DraftRow) => row.original === null;
export const isModified = (row: DraftRow) => row.original !== null && !sameCells(row.cells, row.original);

export function pending(draft: Draft) {
  return {
    added: draft.rows.filter(isNew).length,
    changed: draft.rows.filter(isModified).length,
    removed: draft.removed.length,
  };
}

export const hasChanges = (draft: Draft | null | undefined) => {
  if (!draft) return false;
  const p = pending(draft);
  return p.added + p.changed + p.removed > 0;
};

const remember = (draft: Draft): Snapshot[] => [...draft.undo.slice(-(UNDO_LIMIT - 1)), { rows: draft.rows, removed: draft.removed }];

/** Wpis do komórek (wartości już sprawdzone przez C#); komórki bez zmian pomijane. */
export function setCells(draft: Draft, changes: CellChange[]): Draft {
  const byKey = new Map<string, CellChange[]>();
  for (const c of changes) byKey.set(c.key, [...(byKey.get(c.key) ?? []), c]);
  let touched = false;
  const rows = draft.rows.map((row) => {
    const list = byKey.get(row.key);
    if (!list) return row;
    const cells = [...row.cells];
    let problems = row.problems;
    for (const c of list) {
      if ((cells[c.column] ?? '') === (c.value ?? '') && !problems.some((p) => p.column === c.column) && !c.problem) continue;
      cells[c.column] = c.value;
      problems = [...problems.filter((p) => p.column !== c.column), ...(c.problem ? [c.problem] : [])];
    }
    if (sameCells(cells, row.cells) && problems === row.problems) return row;
    touched = true;
    return { ...row, cells, problems };
  });
  return touched ? { ...draft, rows, undo: remember(draft) } : draft;
}

/** Nowy pusty wiersz za wierszem `after` (klucz) albo na końcu; zwraca też klucz nowego wiersza. */
export function addRow(draft: Draft, columns: number, after?: string): { draft: Draft; key: string } {
  const key = `n${draft.seq}`;
  const row: DraftRow = { key, rowId: null, version: null, cells: Array<string | null>(columns).fill(null), inherited: false, original: null, problems: [] };
  const index = after === undefined ? -1 : draft.rows.findIndex((r) => r.key === after);
  const rows = index < 0 ? [...draft.rows, row] : [...draft.rows.slice(0, index + 1), row, ...draft.rows.slice(index + 1)];
  return { draft: { ...draft, rows, seq: draft.seq + 1, undo: remember(draft) }, key };
}

/** Usunięcie wierszy; dziedziczone zostają (liczba w wyniku). Wiersze z bazy – do usunięcia przy zapisie. */
export function removeRows(draft: Draft, keys: string[]): { draft: Draft; removed: number; inherited: number } {
  const set = new Set(keys);
  const target = draft.rows.filter((r) => set.has(r.key));
  const removable = target.filter((r) => !r.inherited);
  if (removable.length === 0) return { draft, removed: 0, inherited: target.length };
  const gone = new Set(removable.map((r) => r.key));
  const persisted = removable.filter((r) => r.rowId !== null).map<RowInput>((r) => ({ rowId: r.rowId, version: r.version, cells: r.cells }));
  return {
    draft: { ...draft, rows: draft.rows.filter((r) => !gone.has(r.key)), removed: [...draft.removed, ...persisted], undo: remember(draft) },
    removed: removable.length,
    inherited: target.length - removable.length,
  };
}

export function undo(draft: Draft): Draft {
  const last = draft.undo[draft.undo.length - 1];
  if (!last) return draft;
  return { ...draft, rows: last.rows, removed: last.removed, undo: draft.undo.slice(0, -1) };
}

/**
 * Wiersze do zapisu (Dictionaries.Save): wszystkie wiersze programu / słownika, a dziedziczone – tylko zmienione, jako nowa zmiana
 * programu (bez RowId). keys – klucz wiersza edytora dla indeksu wiersza żądania (problemy zapisu „wiersz N”).
 */
export function saveRows(draft: Draft): { rows: RowInput[]; removed: RowInput[]; keys: string[] } {
  const sent = draft.rows.filter((r) => !r.inherited || isModified(r));
  return {
    rows: sent.map((r) => (r.inherited ? { rowId: null, version: null, cells: r.cells } : { rowId: r.rowId, version: r.version, cells: r.cells })),
    removed: draft.removed,
    keys: sent.map((r) => r.key),
  };
}

/** Problemy zapisu przypisane do wierszy edytora (indeks wiersza żądania → klucz). */
export function issueRows(issues: DictionaryIssue[], keys: string[]): Map<string, DictionaryIssue[]> {
  const map = new Map<string, DictionaryIssue[]>();
  for (const issue of issues) {
    const key = issue.row === null ? undefined : keys[issue.row];
    if (key) map.set(key, [...(map.get(key) ?? []), issue]);
  }
  return map;
}

/** Tekst komórki: w kolumnie powiązanej – opis pozycji (imię i nazwisko), inaczej wartość; „tak” dla Boolean. */
export function displayCell(column: DictionaryColumn, value: string | null, lookups: Record<string, LookupOption[]>): string {
  if (value === null || value === '') return '';
  if (column.lookup) return lookups[column.lookup]?.find((o) => o.value.toLowerCase() === value.toLowerCase())?.label ?? value;
  return value;
}

/** Filtr wierszy: fraza w wartości albo opisie dowolnej komórki (bez wielkości liter i polskich znaków). */
export function matches(row: DraftRow, columns: DictionaryColumn[], lookups: Record<string, LookupOption[]>, term: string): boolean {
  const t = normalizeText(term.trim());
  if (!t) return true;
  return row.cells.some((v, i) => {
    if (v === null) return false;
    const column = columns[i];
    return normalizeText(v).includes(t) || (!!column && normalizeText(displayCell(column, v, lookups)).includes(t));
  });
}

export type Sort = { column: number; desc: boolean } | null;

const numeric = (v: string) => Number(v.replace(/\s/g, '').replace(',', '.'));

/** Porównanie wartości kolumny: liczby liczbowo, reszta tekstowo (pl); puste na końcu. */
export function compareCells(column: DictionaryColumn, a: string, b: string): number {
  if (a === '' || b === '') return a === b ? 0 : a === '' ? 1 : -1;
  if (column.type === 'integer' || column.type === 'decimal') {
    const x = numeric(a);
    const y = numeric(b);
    if (!Number.isNaN(x) && !Number.isNaN(y)) return x - y;
  }
  return a.localeCompare(b, 'pl', { sensitivity: 'base', numeric: true });
}

/** Wiersze widoczne: filtr i sortowanie (stabilne; nowe wiersze tam, gdzie je dodano, gdy brak sortowania). */
export function visibleRows(draft: Draft, columns: DictionaryColumn[], lookups: Record<string, LookupOption[]>, term: string, sort: Sort, onlyProblems = false): DraftRow[] {
  let rows = draft.rows.filter((r) => matches(r, columns, lookups, term) && (!onlyProblems || r.problems.length > 0 || isNew(r) || isModified(r)));
  if (sort) {
    const column = columns[sort.column]!;
    const text = (r: DraftRow) => displayCell(column, r.cells[sort.column] ?? null, lookups);
    rows = rows.map((r, i) => ({ r, i })).sort((x, y) => compareCells(column, text(x.r), text(y.r)) * (sort.desc ? -1 : 1) || x.i - y.i).map((x) => x.r);
  }
  return rows;
}

// ---------- wersje robocze (zmiany zostają przy przejściu między słownikami i zakładkami) ----------

const drafts = new Map<string, Draft>();
const draftKey = (project: string | null | undefined, code: string) => `${project ?? ''}|${code}`;

export const getDraft = (project: string | null | undefined, code: string) => drafts.get(draftKey(project, code));
export function putDraft(draft: Draft) {
  if (hasChanges(draft)) drafts.set(draftKey(draft.project, draft.code), draft);
  else drafts.delete(draftKey(draft.project, draft.code));
}
export const dropDraft = (project: string | null | undefined, code: string) => void drafts.delete(draftKey(project, code));
/** Słowniki (kody) z niezapisanymi zmianami w zakresie (program albo globalne). */
export const unsavedDictionaries = (project: string | null | undefined) =>
  [...drafts.values()].filter((d) => (d.project ?? '') === (project ?? '')).map((d) => d.code);
