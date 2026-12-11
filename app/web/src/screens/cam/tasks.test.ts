import { describe, expect, it } from 'vitest';
import type { CamTask } from '../../bridge/contracts/cam';
import { editPercent, groups, remainingHours, taskChanges, taskErrors, toggleDone, toTaskRows, wpPercent } from './tasks';

const task = (over: Partial<CamTask>): CamTask => ({
  taskId: 1, version: 1, parentId: 'po:1', parent: 'WP', onWp: true, name: 'Zadanie', weight: 100, percentComplete: 0,
  baselineStart: null, baselineFinish: null, actualStart: null, actualFinish: null, ...over,
});
const today = '2026-12-11';

describe('zadania WP w formularzu CAM', () => {
  const saved = [
    task({ taskId: 1, weight: 20, percentComplete: 100, actualFinish: '2026-05-01' }),
    task({ taskId: 2, weight: 50, percentComplete: 40 }),
    task({ taskId: 3, weight: 30 }),
  ];

  it('zaawansowanie WP to ważona suma zadań wiersza WP', () => {
    expect(wpPercent(toTaskRows(saved))).toBe(40);   // 20 + 50 × 40% = 40
  });

  it('odhaczenie ustawia 100% i Actual Finish na dziś, odznaczenie wraca do % sprzed odhaczenia', () => {
    const rows = toTaskRows(saved);
    const done = toggleDone(rows[1]!, true, saved[1], today);
    expect([done.percentComplete, done.actualFinish]).toEqual([100, today]);
    const back = toggleDone(done, false, saved[1], today);
    expect([back.percentComplete, back.actualFinish, back.text]).toEqual([40, null, '40']);
    expect(wpPercent([rows[0]!, done, rows[2]!])).toBe(70);
  });

  it('odznaczenie zadania zapisanego jako ukończone – 0% bez Actual Finish', () => {
    const r = toggleDone(toTaskRows(saved)[0]!, false, saved[0], today);
    expect([r.percentComplete, r.actualFinish]).toEqual([0, null]);
  });

  it('ukończone wcześniej zadanie zachowuje swój Actual Finish', () => {
    const r = toggleDone({ ...toTaskRows(saved)[0]!, percentComplete: 0 }, true, saved[0], today);
    expect(r.actualFinish).toBe('2026-05-01');
  });

  it('% częściowy: przecinek, zakres 0–100, błąd zostawia wartość', () => {
    const row = toTaskRows(saved)[2]!;
    expect(editPercent(row, '12,5', today).percentComplete).toBe(12.5);
    const bad = editPercent(row, '120', today);
    expect([bad.percentComplete, bad.error]).toEqual([0, 'liczba 0–100']);
    expect(taskErrors([bad])).toHaveLength(1);
  });

  it('do zapisu idą tylko zmienione zadania z wersją, z której zaczynano', () => {
    const rows = toTaskRows(saved);
    rows[2] = editPercent(rows[2]!, '100', today);
    expect(taskChanges(saved, rows)).toEqual([{ taskId: 3, version: 1, percentComplete: 100, actualStart: null, actualFinish: today }]);
  });

  it('zadania pod kilkoma wierszami w WP – procent przy wierszach, bez jednego procentu WP', () => {
    const rows = toTaskRows([task({ taskId: 1, parentId: 'p1s:A', parent: 'A', onWp: false, percentComplete: 50 }),
      task({ taskId: 2, parentId: 'p1s:B', parent: 'B', onWp: false, percentComplete: 10 })]);
    expect(groups(rows).map((g) => g.percent)).toEqual([50, 10]);
    expect(wpPercent(rows)).toBeNull();
    expect(wpPercent(rows.slice(0, 1))).toBe(50);
  });

  it('podpowiedź godzin: BAC × (100% − zaawansowanie)', () => {
    expect(remainingHours(1000, 40)).toBe(600);
    expect(remainingHours(0, 40)).toBeNull();
    expect(remainingHours(1000, null)).toBeNull();
  });

  it('Actual Start po Actual Finish – błąd przed zapisem', () => {
    expect(taskErrors(toTaskRows([task({ actualStart: '2026-06-01', actualFinish: '2026-05-01' })]))).toEqual(['Zadanie: Actual Start później niż Actual Finish']);
  });
});
