import { describe, expect, it } from 'vitest';
import type { PoNode, StructureTask } from '../../../bridge/contracts/objectives';
import type { StructureGridRow, StructureRow } from '../../../bridge/contracts/structure';
import { virtualNode } from '../objectives/tree';
import { composeRows, display } from './model';
import { addTask, parentPercent, parentRange, pruneTasks, statusOf, taskChangeCount, taskIssues, taskPatch } from './tasks';

const task = (key: number, weight: number, percentComplete: number, parent: Partial<StructureTask> = { parentKey: 1, parentP1s: null }): StructureTask => ({
  key, taskId: key > 0 ? key : null, version: key > 0 ? 1 : null, parentKey: null, parentP1s: null, sortOrder: key, name: `Z${key}`, weight, percentComplete,
  baselineStart: null, baselineFinish: null, actualStart: null, actualFinish: null, ...parent,
});
const noRange = () => ({ name: 'Węzeł', range: { start: null, finish: null } });

describe('Zadania (Tasks) – % Complete rodzica i status', () => {
  it('ParentTaskPercent = Σ Weight × % Complete / 100', () => {
    expect(parentPercent([task(1, 60, 50), task(2, 40, 100)])).toBe(70);
    expect(parentPercent([task(1, 100, 0)])).toBe(0);
    expect(parentPercent([])).toBeNull();
  });

  it('status z % Complete – Completed wyłącznie przy 100%', () => {
    expect(statusOf(0)).toBe('Planned');
    expect(statusOf(0.5)).toBe('InProgress');
    expect(statusOf(99.99)).toBe('InProgress');
    expect(statusOf(100)).toBe('Completed');
  });

  it('pierwsze zadanie – waga 100, kolejne – reszta do 100', () => {
    const first = addTask([], { parentKey: 1, parentP1s: null });
    expect(first.tasks[0]!.weight).toBe(100);
    const second = addTask([task(5, 70, 0)], { parentKey: 1, parentP1s: null });
    expect(second.tasks.find((t) => t.key === second.key)!.weight).toBe(30);
    expect(second.key).toBeLessThan(0);
  });

  it('edycja komórki zadania: liczba z przecinkiem, pusta data – null, pusta nazwa – bez zmiany', () => {
    expect(taskPatch('TaskPercent', '12,5')).toEqual({ percentComplete: 12.5 });
    expect(taskPatch('TaskWeight', '40')).toEqual({ weight: 40 });
    expect(taskPatch('Start', '')).toEqual({ baselineStart: null });
    expect(taskPatch('Name', '  ')).toBeNull();
    expect(taskPatch('Acwp', '1')).toBeNull();
  });
});

describe('Zadania (Tasks) – kontrola przed zapisem', () => {
  it('suma wag pod rodzicem musi wynosić 100', () => {
    expect(taskIssues([task(1, 60, 0), task(2, 40, 0)], noRange)).toEqual([]);
    const issues = taskIssues([task(1, 60, 0), task(2, 30, 0)], noRange);
    expect(issues.map((i) => i.message)).toEqual(['Suma wag zadań pod „Węzeł” wynosi 90 – musi wynosić 100']);
    // osobne grupy rodziców: węzeł 1 i element P1S
    expect(taskIssues([task(1, 100, 0), task(2, 100, 0, { parentKey: null, parentP1s: 'AC-1.2' })], noRange)).toEqual([]);
  });

  it('waga > 0 i % Complete 0–100', () => {
    const messages = taskIssues([task(1, 0, 0), task(2, 100, 120)], noRange).map((i) => i.message);
    expect(messages).toContain('Z1: waga zadania musi być większa od 0');
    expect(messages).toContain('Z2: % Complete musi być w zakresie 0–100');
  });

  it('daty poza zakresem rodzica – błąd z komunikatem; brak dat rodzica – bez ograniczenia', () => {
    const t = { ...task(1, 100, 0), baselineStart: '2026-01-10', actualFinish: '2026-07-01' };
    const ranged = () => ({ name: 'WP kabiny', range: { start: '2026-02-01', finish: '2026-06-30' } });
    expect(taskIssues([t], ranged).map((i) => i.message)).toEqual([
      'Z1: Baseline Start (2026-01-10) poza zakresem dat „WP kabiny” (2026-02-01 – 2026-06-30)',
      'Z1: Actual Finish (2026-07-01) poza zakresem dat „WP kabiny” (2026-02-01 – 2026-06-30)',
    ]);
    expect(taskIssues([t], noRange)).toEqual([]);
  });

  it('zakres rodzica bez własnych dat – daty WP, w którym leży', () => {
    const rows = new Map<string, StructureRow>([
      ['po:1', { id: 'po:1', parentId: null, wp: 'AC-1', start: '2026-01-01', finish: '2026-12-31' } as unknown as StructureRow],
      ['p1s:AC-1.2', { id: 'p1s:AC-1.2', parentId: 'po:1', wp: null, inheritedWp: 'AC-1', start: null, finish: null } as unknown as StructureRow],
    ]);
    expect(parentRange(rows, rows.get('p1s:AC-1.2')!)).toEqual({ start: '2026-01-01', finish: '2026-12-31' });
  });
});

describe('Zadania (Tasks) w tabeli struktury', () => {
  const node = (key: number, parentKey: number | null, name: string): PoNode => ({ ...virtualNode(key, parentKey, name), nodeId: key, version: 1 });
  const serverRow = (id: string, kind: 'objective' | 'p1s', name: string, extra: Partial<StructureRow> = {}): StructureGridRow => ({
    row: {
      id, parentId: null, depth: 0, kind, nodeKey: kind === 'objective' ? Number(id.slice(3)) : null, isVirtual: kind === 'objective', name, wbsElement: null, p1s: null, note: null,
      isGreyed: false, wp: null, cam: null, costCategory: null, wps: [], gap: null, hasChildren: false, status: null, camEstimate: null, camTone: null, wpKey: null,
      inheritedWp: null, sameCodeAs: null, ...extra,
    },
    editable: [],
  });
  const tree = [node(1, null, 'Kabina')];
  const server = [serverRow('po:1', 'objective', 'Kabina'), serverRow('p1s:AC-1.2', 'p1s', 'Podłoga', { parentId: 'po:1', p1s: 'AC-1.2' })];

  it('wiersze zadań pod węzłem i wierszem P1S, „% Complete (Tasks)” rodzica liczony na żywo', () => {
    const tasks = [task(1, 60, 50), task(2, 40, 100), task(3, 100, 25, { parentKey: null, parentP1s: 'ac-1.2' })];
    const [kabina] = composeRows(server, tree, tree, true, [], tasks);
    expect(kabina!.subRows.map((r) => r.row.kind)).toEqual(['task', 'task', 'p1s']);
    expect(kabina!.row['taskPercent']).toBe(70);
    const column = { key: 'TaskPercent', header: '', group: '', description: '', width: 1, mono: false, right: true, editor: null };
    expect(display(kabina!.row, column)).toBe('70,0%');
    const p1s = kabina!.subRows[2]!;
    expect(p1s.row['taskPercent']).toBe(25);
    expect(p1s.subRows[0]!.row.status).toBe('InProgress');
    // zmiana % Complete zadania – przeliczenie rodzica
    const changed = composeRows(server, tree, tree, true, [], [{ ...tasks[0]!, percentComplete: 100 }, tasks[1]!]);
    expect(changed[0]!.row['taskPercent']).toBe(100);
    // edycja tylko w trybie edycji: nazwa, waga, % Complete, daty
    expect(kabina!.subRows[0]!.editable).toEqual(['Name', 'TaskWeight', 'TaskPercent', 'Start', 'Finish', 'ActualStart', 'ActualFinish']);
    expect(composeRows(server, tree, tree, false, [], tasks)[0]!.subRows[0]!.editable).toEqual([]);
  });

  it('usunięcie węzła usuwa jego zadania; zmiany zadań liczą się do niezapisanych', () => {
    const tasks = [task(1, 100, 0), task(2, 100, 0, { parentKey: 9 })];
    expect(pruneTasks(tasks, tree)).toEqual([tasks[0]]);
    expect(taskChangeCount(tasks, [{ ...tasks[0]!, weight: 50 }])).toBe(2);   // zmienione + usunięte
  });
});
