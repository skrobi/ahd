// Zadania (Tasks) pod węzłami struktury – logika bez Reacta (testy: tasks.test.ts); ta sama co StructureTasks.cs w C#
// (docs/performance-objectives.md, rozdz. 4.2b). Tylko wyświetlanie – bez wpływu na EVM, BCWP i przebieg.
import type { StructureTask } from '../../../bridge/contracts/objectives';
import type { StructureRow } from '../../../bridge/contracts/structure';
import type { Tree } from '../objectives/tree';

export type TaskList = readonly StructureTask[];
export type TaskStatus = 'Planned' | 'InProgress' | 'Completed';

/** Planned – 0%, InProgress – powyżej 0 i poniżej 100%, Completed – wyłącznie 100%. */
export function statusOf(percentComplete: number): TaskStatus {
  return percentComplete >= 100 ? 'Completed' : percentComplete > 0 ? 'InProgress' : 'Planned';
}

/** „% Complete (Tasks)” rodzica: Σ (Weight × PercentComplete) / 100 (suma wag = 100); bez zadań – null. */
export function parentPercent(tasks: readonly Pick<StructureTask, 'weight' | 'percentComplete'>[]): number | null {
  return tasks.length === 0 ? null : tasks.reduce((s, t) => s + t.weight * t.percentComplete, 0) / 100;
}

/** Identyfikator wiersza zadania w tabeli. */
export const taskRowId = (key: number) => `task:${key}`;

/** Klucz rodzica zadania – wiersz węzła („po:<klucz>”) albo kod P1S (wielkie litery). */
export const parentId = (t: Pick<StructureTask, 'parentKey' | 'parentP1s'>) =>
  t.parentKey != null ? `po:${t.parentKey}` : `p1s-code:${(t.parentP1s ?? '').trim().toUpperCase()}`;

/** Rodzic nowego zadania z wiersza tabeli: węzeł nakładki – klucz węzła, wiersz P1S z kodem – kod; inne wiersze – null. */
export function parentOf(row: StructureRow, nodeKey: number | null): Pick<StructureTask, 'parentKey' | 'parentP1s'> | null {
  if (row.kind === 'objective' && nodeKey != null) return { parentKey: nodeKey, parentP1s: null };
  if (row.kind === 'p1s' && row.p1s) return { parentKey: null, parentP1s: row.p1s };
  return null;
}

/** Zadania pogrupowane po rodzicu (parentId), w kolejności sortOrder. */
export function byParent(tasks: TaskList): Map<string, StructureTask[]> {
  const map = new Map<string, StructureTask[]>();
  for (const t of tasks) {
    const key = parentId(t);
    map.set(key, [...(map.get(key) ?? []), t]);
  }
  for (const list of map.values()) list.sort((a, b) => a.sortOrder - b.sortOrder);
  return map;
}

/** Następny klucz nowego zadania (ujemny; osobna przestrzeń od węzłów). */
export function newTaskKey(tasks: TaskList): number {
  return Math.min(-1, ...tasks.map((t) => t.key)) - 1;
}

/**
 * Nowe zadanie na końcu zadań rodzica: pierwsze – waga 100, kolejne – reszta do 100 (0, gdy wagi już sumują się do 100 –
 * użytkownik rozdziela wagi; zapis wymaga sumy 100 i wag > 0).
 */
export function addTask(tasks: TaskList, parent: Pick<StructureTask, 'parentKey' | 'parentP1s'>, name = 'Nowe zadanie'): { tasks: TaskList; key: number } {
  const siblings = byParent(tasks).get(parentId(parent)) ?? [];
  const used = siblings.reduce((s, t) => s + t.weight, 0);
  const key = newTaskKey(tasks);
  const task: StructureTask = {
    key, taskId: null, version: null, parentKey: parent.parentKey, parentP1s: parent.parentP1s, sortOrder: siblings.length, name,
    weight: siblings.length === 0 ? 100 : Math.max(0, Math.round((100 - used) * 100) / 100), percentComplete: 0,
    baselineStart: null, baselineFinish: null, actualStart: null, actualFinish: null,
  };
  return { tasks: [...tasks, task], key };
}

export function removeTasks(tasks: TaskList, keys: Iterable<number>): TaskList {
  const set = new Set(keys);
  return tasks.filter((t) => !set.has(t.key));
}

export function updateTask(tasks: TaskList, key: number, patch: Partial<Omit<StructureTask, 'key' | 'taskId' | 'version'>>): TaskList {
  return tasks.map((t) => (t.key === key ? { ...t, ...patch } : t));
}

/** Zadania pod węzłami, których nie ma już w drzewie roboczym – usuwane razem z rodzicem. */
export function pruneTasks(tasks: TaskList, tree: Tree): TaskList {
  const keys = new Set(tree.map((n) => n.key));
  const kept = tasks.filter((t) => t.parentKey == null || keys.has(t.parentKey));
  return kept.length === tasks.length ? tasks : kept;
}

/** Kolumna tabeli → pole zadania (edycja w komórkach wiersza zadania). */
export const TASK_COLUMNS: Record<string, keyof StructureTask> = {
  Name: 'name',
  TaskWeight: 'weight',
  TaskPercent: 'percentComplete',
  Start: 'baselineStart',
  Finish: 'baselineFinish',
  ActualStart: 'actualStart',
  ActualFinish: 'actualFinish',
};

/** Zmiana komórki wiersza zadania → poprawka zadania; null – wartość pominięta (pusta nazwa, liczba nieczytelna). */
export function taskPatch(column: string, value: string): Partial<StructureTask> | null {
  const field = TASK_COLUMNS[column];
  if (!field) return null;
  const v = value.trim();
  if (field === 'name') return v ? { name: v } : null;
  if (field === 'weight' || field === 'percentComplete') {
    const n = Number(v.replace(/\s/g, '').replace(',', '.'));
    return v === '' ? { [field]: 0 } : Number.isFinite(n) ? { [field]: n } : null;
  }
  return { [field]: v || null };
}

/** Liczba zmienionych, dodanych i usuniętych zadań względem zapisanych. */
export function taskChangeCount(original: TaskList, tasks: TaskList): number {
  const sig = (t: StructureTask) =>
    [t.parentKey, t.parentP1s, t.sortOrder, t.name, t.weight, t.percentComplete, t.baselineStart, t.baselineFinish, t.actualStart, t.actualFinish].join('|');
  const before = new Map(original.map((t) => [t.key, sig(t)]));
  const after = new Map(tasks.map((t) => [t.key, sig(t)]));
  let count = 0;
  for (const [key, s] of after) if (before.get(key) !== s) count++;
  for (const key of before.keys()) if (!after.has(key)) count++;
  return count;
}

/** Zakres dat dla zadań wiersza: Baseline Start / Finish wiersza, a bez nich – WP, w którym leży wiersz (jak StructureTasks.ParentRange). */
export function parentRange(rows: ReadonlyMap<string, StructureRow>, parent: StructureRow): { start: string | null; finish: string | null } {
  const start = (parent['start'] as string | null | undefined) ?? null;
  const finish = (parent['finish'] as string | null | undefined) ?? null;
  if (start || finish) return { start, finish };
  if (parent.inheritedWp) {
    for (let id = parent.parentId, a = id ? rows.get(id) : undefined; a; id = a.parentId, a = id ? rows.get(id) : undefined)
      if (a.wp?.toUpperCase() === parent.inheritedWp.toUpperCase()) return { start: (a['start'] as string | null) ?? null, finish: (a['finish'] as string | null) ?? null };
  }
  return { start: null, finish: null };
}

const fmt = (n: number) => String(Math.round(n * 100) / 100).replace('.', ',');

/**
 * Kontrola zadań przed zapisem (jak StructureTasks.Validate; C# sprawdza ponownie): nazwa, Weight > 0, % Complete 0–100, suma wag pod
 * rodzicem = 100, start nie później niż koniec, daty w zakresie rodzica. parentRow – wiersz rodzica (null – nowy węzeł, bez kontroli dat).
 */
export function taskIssues(tasks: TaskList, parentRow: (task: StructureTask) => { name: string; range: { start: string | null; finish: string | null } } | null): Array<{ key: number; message: string }> {
  const issues: Array<{ key: number; message: string }> = [];
  for (const t of tasks) {
    const at = t.name.trim() || 'Zadanie';
    if (!t.name.trim()) issues.push({ key: t.key, message: 'Zadanie bez nazwy' });
    if (!(t.weight > 0)) issues.push({ key: t.key, message: `${at}: waga zadania musi być większa od 0` });
    if (!(t.percentComplete >= 0 && t.percentComplete <= 100)) issues.push({ key: t.key, message: `${at}: % Complete musi być w zakresie 0–100` });
    if (t.baselineStart && t.baselineFinish && t.baselineStart > t.baselineFinish) issues.push({ key: t.key, message: `${at}: Baseline Start później niż Baseline Finish` });
    if (t.actualStart && t.actualFinish && t.actualStart > t.actualFinish) issues.push({ key: t.key, message: `${at}: Actual Start później niż Actual Finish` });
  }
  for (const list of byParent(tasks).values()) {
    const parent = parentRow(list[0]!);
    const name = parent?.name ?? list[0]!.parentP1s ?? 'węzeł';
    const sum = list.reduce((s, t) => s + t.weight, 0);
    if (Math.round(sum * 100) / 100 !== 100) issues.push({ key: list[0]!.key, message: `Suma wag zadań pod „${name}” wynosi ${fmt(sum)} – musi wynosić 100` });
    const { start, finish } = parent?.range ?? { start: null, finish: null };
    if (!start && !finish) continue;
    for (const t of list)
      for (const [label, d] of [['Baseline Start', t.baselineStart], ['Baseline Finish', t.baselineFinish], ['Actual Start', t.actualStart], ['Actual Finish', t.actualFinish]] as const)
        if (d && ((start && d < start) || (finish && d > finish)))
          issues.push({ key: t.key, message: `${t.name.trim()}: ${label} (${d}) poza zakresem dat „${name}” (${start ?? '…'} – ${finish ?? '…'})` });
  }
  return issues;
}
