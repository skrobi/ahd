import { describe, expect, it } from 'vitest';
import { pageNumbers } from './components/Pagination';
import { compareValues, countBy, filterRows, normalizeText, paginate, searchRows, sortRows } from './table';

type Row = { name: string; n: number | null; status: string };
const rows: Row[] = [
  { name: 'Import 10', n: 3, status: 'ok' },
  { name: 'Import 2', n: null, status: 'error' },
  { name: 'Łódź', n: 1, status: 'ok' },
  { name: 'import 1', n: 2, status: 'warning' },
];

describe('sortowanie', () => {
  it('tekst po polsku z liczbami naturalnie', () => {
    expect(sortRows(rows, (r) => r.name, 'asc').map((r) => r.name)).toEqual(['import 1', 'Import 2', 'Import 10', 'Łódź']);
  });

  it('puste wartości na końcu w obu kierunkach', () => {
    expect(sortRows(rows, (r) => r.n, 'asc').map((r) => r.n)).toEqual([1, 2, 3, null]);
    expect(sortRows(rows, (r) => r.n, 'desc').map((r) => r.n)).toEqual([3, 2, 1, null]);
  });

  it('daty i stabilność', () => {
    expect(compareValues(new Date(2026, 1, 1), new Date(2026, 0, 1))).toBeGreaterThan(0);
    const same = sortRows(rows, (r) => r.status === 'ok', 'asc');
    expect(same.filter((r) => r.status === 'ok').map((r) => r.name)).toEqual(['Import 10', 'Łódź']);
  });

  it('bez funkcji – kopia bez zmian', () => {
    const copy = sortRows(rows, undefined, 'asc');
    expect(copy).toEqual(rows);
    expect(copy).not.toBe(rows);
  });
});

describe('wyszukiwanie i filtry', () => {
  it('bez polskich znaków i wielkości liter, każde słowo', () => {
    expect(normalizeText('ŁÓDŹ Żółw')).toBe('lodz zolw');
    expect(searchRows(rows, 'lodz', (r) => [r.name]).map((r) => r.name)).toEqual(['Łódź']);
    expect(searchRows(rows, 'import 1', (r) => [r.name]).map((r) => r.name)).toEqual(['Import 10', 'import 1']);
    expect(searchRows(rows, '  ', (r) => [r.name])).toHaveLength(4);
  });

  it('filtry: OR w grupie, AND między grupami, pusta grupa bez ograniczenia', () => {
    const value = (r: Row, key: string) => (key === 'status' ? r.status : r.name);
    expect(filterRows(rows, { status: ['ok', 'warning'] }, value)).toHaveLength(3);
    expect(filterRows(rows, { status: ['ok'], name: ['Łódź'] }, value)).toHaveLength(1);
    expect(filterRows(rows, { status: [] }, value)).toHaveLength(4);
    expect(countBy(rows, (r) => r.status)).toEqual({ ok: 2, error: 1, warning: 1 });
  });
});

describe('stronicowanie', () => {
  it('zakres i strona poza zakresem', () => {
    const items = Array.from({ length: 37 }, (_, i) => i);
    expect(paginate(items, 2, 15)).toMatchObject({ page: 2, pageCount: 3, total: 37, from: 16, to: 30 });
    expect(paginate(items, 9, 15)).toMatchObject({ page: 3, from: 31, to: 37 });
    expect(paginate([], 1, 15)).toMatchObject({ page: 1, pageCount: 1, from: 0, to: 0 });
  });

  it('numery stron z przerwami', () => {
    expect(pageNumbers(1, 1)).toEqual([1]);
    expect(pageNumbers(5, 10)).toEqual([1, null, 4, 5, 6, null, 10]);
    expect(pageNumbers(2, 4)).toEqual([1, 2, 3, 4]);
  });
});
