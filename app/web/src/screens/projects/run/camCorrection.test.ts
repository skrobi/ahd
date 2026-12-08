import { describe, expect, it } from 'vitest';
import { changedLines, editRow, hasErrors, toCorrection } from './camCorrection';

const lines = [
  { kind: 'H' as const, label: 'Godziny ETC', year: 2026, proposal: 400, value: 420 },
  { kind: 'M' as const, label: 'Materiały', year: 2026, proposal: null, value: 12000 },
];

describe('camCorrection', () => {
  it('bez zmian – nic do zapisu', () => {
    const rows = toCorrection(lines);
    expect(rows[0]!.text).toBe('420');
    expect(changedLines(rows)).toEqual([]);
  });

  it('zmieniony rok po polsku trafia do zapisu, pozostałe nie', () => {
    const rows = toCorrection(lines);
    rows[1] = editRow(rows[1]!, '12 500,50');
    expect(changedLines(rows)).toEqual([{ kind: 'M', year: 2026, value: 12500.5 }]);
    expect(rows[1]!.original).toBe(12000);
  });

  it('wartość ujemna albo tekst – błąd, bez zapisu', () => {
    const rows = toCorrection(lines);
    rows[0] = editRow(rows[0]!, '-5');
    expect(hasErrors(rows)).toBe(true);
    expect(changedLines(rows)).toEqual([]);
    rows[0] = editRow(rows[0]!, '');
    expect(hasErrors(rows)).toBe(false);
    expect(changedLines(rows)).toEqual([{ kind: 'H', year: 2026, value: 0 }]);
  });
});
