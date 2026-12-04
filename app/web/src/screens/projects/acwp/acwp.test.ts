import { describe, expect, it } from 'vitest';
import { acwpEntry, axis, initialQuery, percent, setAcwpEntry, shareOf, signed, trend } from './acwp';

describe('Zmiany ACWP – pomocnicze', () => {
  it('zmiana ze znakiem i kierunek', () => {
    expect(signed(1234)).toBe('+1234'.replace('1234', (1234).toLocaleString('pl-PL')));
    expect(signed(-5)).toBe('−5');
    expect(signed(0.001)).toBe('0');
    expect([trend(3), trend(-3), trend(0)]).toEqual(['is-up', 'is-down', 'is-flat']);
    expect(percent(null)).toBe('nowy koszt');
    expect(percent(-12.5)).toBe('−12,5%');
  });

  it('udział w zmianie liczony z wartości bezwzględnych', () => {
    expect(shareOf(-30, [70, -30])).toBeCloseTo(0.3);
    expect(shareOf(0, [0, 0])).toBe(0);
  });

  it('oś wykresu obejmuje zero i wartości ujemne', () => {
    const a = axis([-10, 100]);
    expect(a.min).toBe(-10);
    expect(a.max).toBeGreaterThan(100);
    expect(axis([]).span).toBeGreaterThan(0);
  });

  it('wejście z komórki struktury zawęża zapytanie, bez wejścia – cały program', () => {
    expect(initialQuery('X', acwpEntry('X'))).toMatchObject({ project: 'X', kind: null, wbsElements: null, mode: 'runs', onlyChanges: true });
    setAcwpEntry('Y', { kind: 'Materials', wbsElements: ['A.1'], scope: 'Wiersz', from: 'structure' });
    expect(initialQuery('Y', acwpEntry('Y'))).toMatchObject({ kind: 'Materials', wbsElements: ['A.1'] });
  });
});
