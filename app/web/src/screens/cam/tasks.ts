import type { CamTask, CamTaskProgress } from '../../bridge/contracts/cam';
import { parentPercent } from '../projects/structure/tasks';
import { parseNumber } from '../projects/structure/model';

// Zadania WP w formularzu estymacji CAM (docs/performance-objectives.md, rozdz. 4.2b): odhaczenie „zrealizowane” albo % częściowy, daty
// rzeczywiste; zaawansowanie z zadań (ważona suma – jak „% Complete (Tasks)” w Strukturze) i podpowiedź godzin. Bez wpływu na EVM i przebieg.

/** Zadanie w edycji: % jako tekst (liczba po polsku) i błąd wpisu. */
export type TaskRow = CamTask & { text: string; error: string | null };

export const toTaskRows = (tasks: readonly CamTask[]): TaskRow[] => tasks.map((t) => ({ ...t, text: pct(t.percentComplete), error: null }));

const pct = (v: number) => String(Math.round(v * 100) / 100).replace('.', ',');

/**
 * Nowy % zadania: 100 – Actual Finish = dziś, gdy pusty; poniżej 100 – bez Actual Finish (zadanie nieukończone); powyżej 0 – Actual Start
 * zostaje, jaki był (CAM uzupełnia, gdy zna).
 */
function withPercent(row: TaskRow, percent: number, text: string, today: string): TaskRow {
  return { ...row, text, error: null, percentComplete: percent, actualFinish: percent >= 100 ? row.actualFinish ?? today : null };
}

/** Odhaczenie „zrealizowane”: 100% (Actual Finish – dziś, gdy pusty); odznaczenie – % sprzed odhaczenia (saved), a gdy było 100 – 0%. */
export function toggleDone(row: TaskRow, done: boolean, saved: CamTask | undefined, today: string): TaskRow {
  if (done) return withPercent(row, 100, '100', today);
  const back = saved && saved.percentComplete < 100 ? saved.percentComplete : 0;
  return withPercent(row, back, pct(back), today);
}

/** Wpis % zadania: pusty – 0; liczba 0–100 (przecinek albo kropka); inaczej – wartość zostaje, błąd. */
export function editPercent(row: TaskRow, text: string, today: string): TaskRow {
  const parsed = parseNumber(text.trim() === '' ? '0' : text);
  const value = parsed === null || parsed === '' ? NaN : Number(parsed.replace(',', '.'));
  return Number.isFinite(value) && value >= 0 && value <= 100 ? withPercent(row, value, text, today) : { ...row, text, error: 'liczba 0–100' };
}

export function editDate(row: TaskRow, field: 'actualStart' | 'actualFinish', value: string): TaskRow {
  return { ...row, [field]: value || null };
}

/** Zadania pogrupowane po wierszu rodzica (kolejność jak w strukturze) z „% Complete (Tasks)” rodzica. */
export function groups(rows: readonly TaskRow[]): Array<{ parentId: string; parent: string; onWp: boolean; percent: number | null; rows: TaskRow[] }> {
  const map = new Map<string, TaskRow[]>();
  for (const r of rows) map.set(r.parentId, [...(map.get(r.parentId) ?? []), r]);
  return [...map.entries()].map(([parentId, list]) => ({ parentId, parent: list[0]!.parent, onWp: list[0]!.onWp, percent: parentPercent(list), rows: list }));
}

/**
 * Zaawansowanie WP z zadań: zadania wiersza WP (jak „% Complete (Tasks)” wiersza WP w Strukturze), a bez nich – zadania jedynego wiersza
 * w WP; zadania pod kilkoma wierszami w WP bez zadań wiersza WP – null (procenty tylko przy wierszach).
 */
export function wpPercent(rows: readonly TaskRow[]): number | null {
  const all = groups(rows);
  const own = all.find((g) => g.onWp);
  return own ? own.percent : all.length === 1 ? all[0]!.percent : null;
}

/** Godziny do wykonania wg zadań: BAC godzin × (100% − zaawansowanie); bez BAC godzin albo zaawansowania – null. */
export function remainingHours(bacHours: number, percent: number | null): number | null {
  return percent === null || !(bacHours > 0) ? null : Math.max(0, bacHours * (1 - percent / 100));
}

/** Zmienione zadania względem zapisanych – do Cam.SaveTasks. */
export function taskChanges(saved: readonly CamTask[], rows: readonly TaskRow[]): CamTaskProgress[] {
  const before = new Map(saved.map((t) => [t.taskId, t]));
  return rows
    .filter((r) => {
      const b = before.get(r.taskId);
      return !b || b.percentComplete !== r.percentComplete || b.actualStart !== r.actualStart || b.actualFinish !== r.actualFinish;
    })
    .map((r) => ({ taskId: r.taskId, version: r.version, percentComplete: r.percentComplete, actualStart: r.actualStart, actualFinish: r.actualFinish }));
}

/** Kontrola przed zapisem (C# sprawdza ponownie z zakresem dat rodzica): wpis %, Actual Start nie później niż Actual Finish. */
export function taskErrors(rows: readonly TaskRow[]): string[] {
  const errors: string[] = [];
  for (const r of rows) {
    if (r.error) errors.push(`${r.name}: % Complete – ${r.error}`);
    if (r.actualStart && r.actualFinish && r.actualStart > r.actualFinish) errors.push(`${r.name}: Actual Start później niż Actual Finish`);
  }
  return errors;
}
