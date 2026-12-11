// Tabela struktury – logika bez Reacta (testy: model.test.ts): wiersze tabeli z wierszy serwera i roboczego drzewa nakładki,
// formatowanie i odczyt wartości komórek, schowek (TSV jak w Excelu).
import type { PoNode, StructureTask } from '../../../bridge/contracts/objectives';
import type { NewElementCandidate, StructureColumn, StructureGridRow, StructureRow } from '../../../bridge/contracts/structure';
import { flatten, type Tree } from '../objectives/tree';
import { byParent, parentPercent, statusOf, TASK_COLUMNS, taskRowId, type TaskList } from './tasks';

/** Wiersz tabeli: dane serwera (albo nowy węzeł z drzewa roboczego), węzeł nakładki, kolumny edytowalne, dzieci. */
export type GridRow = {
  id: string;
  row: StructureRow;
  node: PoNode | null;
  editable: string[];
  /** Węzeł roboczy bez wiersza w bazie (nowy węzeł wirtualny / element) – sumy po zapisie. */
  pending: boolean;
  /** Węzeł przeniesiony pod innego rodzica albo przemianowany w drzewie roboczym (niezapisany). */
  moved: boolean;
  /** Element PSP z ACTUALS spoza nakładki (tryb edycji) – „nowy”, do dodania jako element CES pod rodzicem. */
  candidate?: NewElementCandidate;
  /** Zadanie (Task) pod węzłem / wierszem P1S – wiersz z wersji roboczej, zmiany komórek trafiają do zadania. */
  task?: StructureTask;
  subRows: GridRow[];
};

/** Identyfikator wiersza kandydata (nowy element PSP z ACTUALS). */
export const candidateId = (wbs: string) => `new:${wbs}`;

const objectiveId = (key: number) => `po:${key}`;

function pendingRow(node: PoNode): StructureRow {
  return {
    id: objectiveId(node.key), parentId: null, depth: 0, kind: 'objective', nodeKey: node.key, isVirtual: node.isVirtual, name: node.name, wbsElement: node.wbsElement,
    p1s: node.legacyWbs, note: null, isGreyed: false, wp: null, cam: null, costCategory: null, wps: [], gap: null, hasChildren: false, status: null, camEstimate: null, camTone: null,
    wpKey: null, inheritedWp: null, sameCodeAs: null,
  };
}

function candidateRow(c: NewElementCandidate): StructureRow {
  return {
    ...pendingRow({ key: 0, isVirtual: false, name: c.wbsElement, wbsElement: c.wbsElement, legacyWbs: null } as PoNode),
    id: candidateId(c.wbsElement), nodeKey: null, name: `${c.name?.trim() || c.wbsElement} – nowy z ACTUALS`, acwp: c.acwp, acHours: c.hours,
  };
}

function taskRow(t: StructureTask, parentId: string): StructureRow {
  return {
    ...pendingRow({ key: 0, isVirtual: false, name: t.name, wbsElement: null, legacyWbs: null } as PoNode),
    id: taskRowId(t.key), parentId, kind: 'task', nodeKey: null, status: statusOf(t.percentComplete),
    taskWeight: t.weight, taskPercent: t.percentComplete, start: t.baselineStart, finish: t.baselineFinish, actualStart: t.actualStart, actualFinish: t.actualFinish,
  };
}

/** Wiersze zadań pod wierszem rodzica i „% Complete (Tasks)” rodzica (Σ Weight × % Complete / 100) – liczone przy każdej zmianie. */
function withTasks(item: GridRow, list: StructureTask[] | undefined, editing: boolean): GridRow {
  if (!list || list.length === 0) return item;
  const rows = list.map((t): GridRow => ({ id: taskRowId(t.key), row: taskRow(t, item.id), node: null, editable: editing ? Object.keys(TASK_COLUMNS) : [], pending: t.taskId == null, moved: false, task: t, subRows: [] }));
  return { ...item, row: { ...item.row, taskPercent: parentPercent(list) }, subRows: [...rows, ...item.subRows] };
}

/**
 * Wiersze tabeli: węzły nakładki w kolejności drzewa roboczego (przeniesienia, grupy, nowe węzły – od razu widoczne), pod każdym
 * jego rozwinięcie P1S z serwera; na końcu wiersze P1S spoza nakładki. Węzeł usunięty w drzewie roboczym – bez swoich wierszy P1S.
 * Tryb edycji (`editing`): element CES węzła niewirtualnego edytowalny (do drzewa roboczego), pod węzłami kandydaci – elementy PSP
 * z ACTUALS, których nie ma w drzewie roboczym.
 */
export function composeRows(server: StructureGridRow[], draft: Tree | null, saved: Tree, editing = false, candidates: NewElementCandidate[] = [], tasks: TaskList = []): GridRow[] {
  const taskGroups = byParent(tasks);
  const byId = new Map(server.map((r) => [r.row.id, r]));
  const p1sChildren = new Map<string | null, StructureGridRow[]>();
  for (const r of server) {
    if (r.row.kind !== 'p1s') continue;
    const list = p1sChildren.get(r.row.parentId) ?? [];
    list.push(r);
    p1sChildren.set(r.row.parentId, list);
  }
  const savedByKey = new Map(saved.map((n) => [n.key, n]));
  const p1s = (parentId: string): GridRow[] =>
    (p1sChildren.get(parentId) ?? []).map((r) =>
      withTasks({ id: r.row.id, row: r.row, node: null, editable: r.editable, pending: false, moved: false, subRows: p1s(r.row.id) },
        r.row.p1s ? taskGroups.get(`p1s-code:${r.row.p1s.trim().toUpperCase()}`) : undefined, editing));

  const tree = draft ?? saved;
  const items = new Map<number, GridRow>();
  const roots: GridRow[] = [];
  for (const { node } of flatten(tree)) {
    const server = byId.get(objectiveId(node.key));
    const before = savedByKey.get(node.key);
    const row: StructureRow = server ? { ...server.row, name: node.name, p1s: node.legacyWbs ?? server.row.p1s, wbsElement: node.wbsElement } : pendingRow(node);
    const moved = !!before && (before.parentKey !== node.parentKey || before.name !== node.name || before.legacyWbs !== node.legacyWbs || before.wbsElement !== node.wbsElement);
    const editable = server ? server.editable : ['Name', 'P1s'];
    const item: GridRow = { id: row.id, row, node, editable: editing && !node.isVirtual ? [...editable, 'WbsElement'] : editable, pending: !server, moved, subRows: [] };
    items.set(node.key, item);
    if (node.parentKey == null) roots.push(item);
    else items.get(node.parentKey)?.subRows.push(item);
  }
  // Rozwinięcie P1S pod węzłami (po węzłach podrzędnych nakładki – jak w C#).
  for (const item of items.values()) if (!item.pending) item.subRows.push(...p1s(item.id));
  if (editing) {
    const inTree = new Set(tree.map((n) => n.wbsElement?.toUpperCase()).filter(Boolean));
    for (const c of candidates) {
      if (inTree.has(c.wbsElement.toUpperCase())) continue;
      const row = candidateRow(c);
      items.get(c.parentKey)?.subRows.push({ id: row.id, row, node: null, editable: [], pending: false, moved: false, candidate: c, subRows: [] });
    }
  }
  // Wiersze P1S najwyższego poziomu (np. „Elementy P1S spoza struktury”).
  for (const r of p1sChildren.get(null) ?? []) roots.push({ id: r.row.id, row: r.row, node: null, editable: r.editable, pending: false, moved: false, subRows: p1s(r.row.id) });
  // Zadania pod węzłami nakładki (pierwsze wśród dzieci – jak kroki w Cobra) i „% Complete (Tasks)” węzła.
  const attach = (list: GridRow[]): GridRow[] =>
    list.map((g) => {
      const withChildren = g.subRows.length > 0 ? { ...g, subRows: attach(g.subRows) } : g;
      return g.node && !g.task ? withTasks(withChildren, taskGroups.get(`po:${g.node.key}`), editing) : withChildren;
    });
  return tasks.length > 0 ? attach(roots) : roots;
}

const number = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const ratio = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const percent = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const RATIOS = new Set(['SpiHours', 'CpiHours', 'Spi', 'Cpi']);
const PERCENTS = new Set(['PercentComplete', 'PercentDelivered', 'PercentSpent', 'TaskPercent']);

/** Klucz kolumny → pole wiersza (C# PascalCase → JSON camelCase). */
export const field = (key: string) => key.charAt(0).toLowerCase() + key.slice(1);

/** Wartość komórki do pokazania (tekst). */
export function display(row: StructureRow, column: StructureColumn): string {
  const key = column.key;
  if (key === 'Name') return row.name;
  if (key === 'P1s') return row.p1s ?? '';
  if (key === 'Wp') return row.wp ? 'WP' : '';
  if (key === 'Gaps') return row.gap ? '⚠' : '';
  if (key === 'Parts') {
    const parts = row['parts'] as number | null;
    return parts == null ? '' : `${parts} / ${(row['partsDelivered'] as number | null) ?? 0}`;
  }
  const value = row[field(key)];
  if (value === null || value === undefined || value === '') return '';
  if (typeof value === 'number') {
    if (RATIOS.has(key)) return ratio.format(value);
    if (PERCENTS.has(key)) return `${percent.format(value)}%`;
    if (key === 'NextDeliveryYear') return String(value);
    return number.format(value);
  }
  return String(value);
}

/** Wartość komórki do edycji i kopiowania (liczby bez separatora tysięcy, z przecinkiem). */
export function rawValue(row: StructureRow, column: StructureColumn): string {
  if (column.key === 'Wp') return row.wp ? 'true' : 'false';
  if (column.key === 'Name') return row.name;
  if (column.key === 'P1s') return row.p1s ?? '';
  const value = row[field(column.key)];
  if (value === null || value === undefined) return '';
  if (typeof value === 'number') return String(Math.round(value * 100) / 100).replace('.', ',');
  return String(value);
}

/** Liczba wpisana po polsku albo z Excela: „1 234,5”, „1234.5”, „1 234,50 zł” → „1234,5”; null – nie liczba. */
export function parseNumber(text: string): string | null {
  const cleaned = text.replace(/[\s ]/g, '').replace(/zł|PLN|USD|EUR/gi, '');
  if (cleaned === '') return '';
  const normalized = /,\d*$/.test(cleaned) ? cleaned.replace(/\./g, '').replace(',', '.') : cleaned.replace(/,/g, '');
  const value = Number(normalized);
  return Number.isFinite(value) ? String(value).replace('.', ',') : null;
}

/** Data RRRR-MM-DD (także „2026.03.01”, „01.03.2026”); null – nie data. */
export function parseDate(text: string): string | null {
  const t = text.trim();
  if (t === '') return '';
  let m = /^(\d{4})[-./](\d{1,2})[-./](\d{1,2})$/.exec(t);
  let y: number, mo: number, d: number;
  if (m) [y, mo, d] = [Number(m[1]), Number(m[2]), Number(m[3])];
  else {
    m = /^(\d{1,2})[-./](\d{1,2})[-./](\d{4})$/.exec(t);
    if (!m) return null;
    [d, mo, y] = [Number(m[1]), Number(m[2]), Number(m[3])];
  }
  const date = new Date(Date.UTC(y, mo - 1, d));
  if (date.getUTCFullYear() !== y || date.getUTCMonth() !== mo - 1 || date.getUTCDate() !== d) return null;
  return `${y}-${String(mo).padStart(2, '0')}-${String(d).padStart(2, '0')}`;
}

/** Znacznik WP z wpisu: „WP”, „tak”, „x”, „1”, „true” – zaznaczony; puste / „nie” / „0” – odznaczony. */
export function parseCheck(text: string): string {
  return /^(wp|tak|x|1|true|✓)$/i.test(text.trim()) ? 'true' : 'false';
}

/** Tekst ze schowka (TSV z Excela) → wiersze komórek; pusta ostatnia linia pominięta, „"…"” z tabulatorem/nową linią obsłużone. */
export function parseTsv(text: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = '';
  let quoted = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i]!;
    if (quoted) {
      if (ch === '"' && text[i + 1] === '"') {
        cell += '"';
        i++;
      } else if (ch === '"') quoted = false;
      else cell += ch;
    } else if (ch === '"' && cell === '') quoted = true;
    else if (ch === '\t') {
      row.push(cell);
      cell = '';
    } else if (ch === '\n' || ch === '\r') {
      if (ch === '\r' && text[i + 1] === '\n') i++;
      row.push(cell);
      rows.push(row);
      row = [];
      cell = '';
    } else cell += ch;
  }
  if (cell !== '' || row.length > 0) {
    row.push(cell);
    rows.push(row);
  }
  return rows;
}

export function toTsv(cells: string[][]): string {
  const quote = (v: string) => (/[\t\n"]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v);
  return cells.map((r) => r.map(quote).join('\t')).join('\r\n');
}

/** Dlaczego w wierszu nie można zaznaczyć WP (jak StructureEdits.WpBlocked w C#); undefined – można albo WP już jest. */
export function wpBlocked(row: StructureRow): string | undefined {
  if (row.wp) return undefined;
  if (row.kind === 'task') return 'Zadanie (Task) nie jest WP – nie ma budżetu, CAM ani kategorii.';
  if (!row.wpKey) return 'Nowy węzeł – zapisz strukturę, potem zaznacz WP.';
  if (row.inheritedWp) return `Węzeł jest pod WP ${row.inheritedWp} – WP nadrzędny obejmuje poddrzewo.`;
  if (row.sameCodeAs) return `Ten sam kod P1S (${row.wpKey}) co węzeł nadrzędny „${row.sameCodeAs}” – WP zaznacz w nim (kod P1S to jeden WP).`;
  if (row.wps.length > 0) return `W poddrzewie jest WP (${row.wps.slice(0, 3).join(', ')}${row.wps.length > 3 ? '…' : ''}) – jeden WP na ścieżce drzewa.`;
  return undefined;
}

/** Kolumny ACWP z oknem „Zmiany ACWP” (dwuklik / PPM). */
export const ACWP_COLUMNS = ['Acwp', 'AcwpLabor', 'AcwpMaterial', 'AcwpMaterialOverhead', 'AcwpOther'];

/** Niezapisana komórka trybu edycji: ostatnia wartość i wartość z bazy (sprzed pierwszej zmiany). */
export type PendingCell = { rowId: string; column: string; value: string; previous: string };
/** Niezapisane komórki: klucz „wiersz|kolumna” → zmiana. Zapis – „Zapisz strukturę”, jedną paczką. */
export type PendingCells = ReadonlyMap<string, PendingCell>;

/**
 * Zmiany komórek do wersji roboczej: jedna pozycja na komórkę (ostatnia wartość, wartość z bazy – z pierwszej zmiany); komórka,
 * która wróciła do wartości z bazy, wypada z listy.
 */
export function stageCells(pending: PendingCells, changes: Array<{ rowId: string; column: string; value: string; previous: string }>): PendingCells {
  const next = new Map(pending);
  for (const c of changes) {
    const key = `${c.rowId}|${c.column}`;
    const previous = next.get(key)?.previous ?? c.previous;
    if (c.value === previous) next.delete(key);
    else next.set(key, { rowId: c.rowId, column: c.column, value: c.value, previous });
  }
  return next;
}

/** Paczka do Projects.SaveStructureCells: zmiany pogrupowane po wierszach (pusta wartość – wyczyszczenie). */
export function pendingEdits(pending: PendingCells): Array<{ rowId: string; changes: Record<string, string | null> }> {
  const byRow = new Map<string, Record<string, string | null>>();
  for (const c of pending.values()) byRow.set(c.rowId, { ...(byRow.get(c.rowId) ?? {}), [c.column]: c.value === '' ? null : c.value });
  return [...byRow].map(([rowId, changes]) => ({ rowId, changes }));
}

/**
 * Jeden WP na ścieżce drzewa także w zmianach roboczych: wiersz, w którym WP ma zostać zaznaczony, nie może mieć WP (zapisanego
 * albo zaznaczonego, niezapisanego) u przodka ani w poddrzewie. Zwraca nazwę wiersza z WP na ścieżce; undefined – brak konfliktu.
 * Serwer sprawdza to samo względem stanu z bazy (StructureEdits.CanHaveWp) – tu chodzi o dwa niezapisane WP na jednej ścieżce.
 */
export function wpConflict(rows: GridRow[], rowId: string, pending: PendingCells): string | undefined {
  const hasWp = (r: GridRow) => {
    const p = pending.get(`${r.id}|Wp`);
    return p ? p.value === 'true' : r.row.wp != null;
  };
  const below = (r: GridRow): GridRow | undefined => r.subRows.find(hasWp) ?? r.subRows.map(below).find(Boolean);
  const walk = (list: GridRow[], path: GridRow[]): string | undefined | null => {
    for (const r of list) {
      if (r.id === rowId) return (path.find(hasWp) ?? below(r))?.row.name;
      const found = walk(r.subRows, [...path, r]);
      if (found !== null) return found;
    }
    return null;
  };
  return walk(rows, []) ?? undefined;
}

/** CAM per rodzaj kosztu WP („WP i CAM”) – w tabeli w komórce CAM (okno „CAM WP”), bez osobnych kolumn. */
export const KIND_CAMS: ReadonlyArray<{ key: string; label: string }> = [
  { key: 'CamHours', label: 'Godziny (ETC Hours)' },
  { key: 'CamMaterials', label: 'Materiały (Material ETC)' },
  { key: 'CamMaterialOverhead', label: 'Narzut materiałowy (Material Overhead ETC)' },
  { key: 'CamOther', label: 'Inne koszty (Other ETC)' },
];

/** Komórka CAM: CAM główny i CAM-owie rodzajów kosztu po przecinku (bez powtórzeń; puste rodzaje – CAM główny). */
export function camSummary(main: string, kinds: string[], label: (value: string) => string): string {
  const values = [main, ...kinds].filter((v, i, all) => v !== '' && all.findIndex((x) => x.toLowerCase() === v.toLowerCase()) === i);
  return values.map(label).join(', ');
}

/** Rola węzła w drzewie tabeli (ikona kolumny nazwy): WP, wiersz wchodzący do WP (pod WP), węzeł sumujący (ma węzły dzieci), liść. */
export type NodeRole = { icon: 'sparkle' | 'package' | 'sigma' | 'layers' | 'file' | 'checklist'; tone: 'candidate' | 'wp' | 'in-wp' | 'virtual' | 'p1s' | 'plain' | 'task'; title: string };

export function nodeRole(row: StructureRow, isWp: boolean, sums: boolean, candidate: boolean): NodeRole {
  if (row.kind === 'task') return { icon: 'checklist', tone: 'task', title: `Zadanie (Task) – ${row.status ?? ''}; % Complete liczy się do „% Complete (Tasks)” wiersza nadrzędnego` };
  if (candidate) return { icon: 'sparkle', tone: 'candidate', title: 'Nowy element WBS – kandydat do struktury' };
  if (isWp) return { icon: 'package', tone: 'wp', title: 'WP – pakiet pracy (obejmuje poddrzewo)' };
  const icon = sums ? 'sigma' : row.kind === 'p1s' ? 'layers' : 'file';
  if (row.inheritedWp) return { icon, tone: 'in-wp', title: `Wchodzi do WP ${row.inheritedWp}` };
  if (sums) return { icon, tone: row.isVirtual ? 'virtual' : 'plain', title: row.isVirtual ? 'Węzeł wirtualny – suma węzłów podrzędnych' : 'Węzeł sumujący – suma węzłów podrzędnych' };
  return { icon, tone: row.kind === 'p1s' ? 'p1s' : row.isVirtual ? 'virtual' : 'plain', title: row.kind === 'p1s' ? 'Element P1S' : 'Element WBS' };
}

/**
 * Linie drzewa dla płaskiej listy widocznych wierszy (głębokości w kolejności wyświetlania):
 * last – wiersz jest ostatnim dzieckiem rodzica; through[k] – pionowa linia poziomu k biegnie przez wiersz (przodek głębokości k+1 ma dalsze rodzeństwo).
 */
export function treeGuides(depths: number[]): { last: boolean; through: boolean[] }[] {
  const last: boolean[] = new Array(depths.length);
  const later: boolean[] = [];
  for (let i = depths.length - 1; i >= 0; i--) {
    const d = depths[i]!;
    last[i] = !later[d];
    later[d] = true;
    later.length = d + 1;
  }
  const open: boolean[] = [];
  return depths.map((d, i) => {
    const through = open.slice(0, Math.max(0, d - 1));
    open[d] = !last[i];
    open.length = d + 1;
    return { last: last[i]!, through };
  });
}
