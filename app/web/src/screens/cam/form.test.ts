import { describe, expect, it } from 'vitest';
import { addYears, diffText, edit, formatPl, toRows } from './form';

describe('formularz estymacji CAM', () => {
  it('wpis wartości: liczba po polsku, puste – 0, błędny wpis zostawia poprzednią wartość', () => {
    const [row] = toRows([{ year: 2027, proposal: 1200, value: 1200 }], 0);
    expect(edit(row!, '1 250').value).toBe(1250);
    expect(edit(row!, '1250,5').value).toBe(1250.5);
    expect(edit(row!, '').value).toBe(0);
    const bad = edit(row!, 'abc');
    expect([bad.value, bad.error]).toEqual([1200, 'liczba ≥ 0']);
    expect(edit(row!, '-5').error).toBe('liczba ≥ 0');
    expect(diffText(edit(row!, '1300'), 0)).toBe('+100');
    expect(diffText(row!, 0)).toBe('0');
  });

  it('prognozowany koniec w późniejszym roku dokłada wiersze lat', () => {
    const rows = addYears(toRows([{ year: 2026, proposal: 10, value: 10 }], 2), 2028, 2);
    expect(rows.map((r) => [r.year, r.proposal, r.value])).toEqual([[2026, 10, 10], [2027, null, 0], [2028, null, 0]]);
    expect(addYears(rows, 2027, 2)).toHaveLength(3);
    expect(formatPl(1250, 0).replace(/\s/g, ' ')).toBe('1 250');
  });
});
