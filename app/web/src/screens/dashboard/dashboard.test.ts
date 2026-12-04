import { describe, expect, it } from 'vitest';
import { badgeTone, dayLabel, groupByDay, plural, whenLabel } from './dashboard';

const now = new Date(2026, 11, 2, 15, 0); // wtorek 02.12.2026

describe('Pulpit – dni i czasy', () => {
  it('nazwy dni', () => {
    expect(dayLabel(new Date(2026, 11, 2, 1, 0), now)).toBe('Dzisiaj');
    expect(dayLabel(new Date(2026, 11, 1, 23, 0), now)).toBe('Wczoraj');
    expect(dayLabel(new Date(2026, 10, 30, 9, 0), now)).toBe('poniedziałek 30.11');
    expect(dayLabel(new Date(2026, 10, 20, 9, 0), now)).toBe('20.11.2026');
  });

  it('czas w liście', () => {
    expect(whenLabel(new Date(2026, 11, 2, 8, 5).toISOString(), now)).toBe('dziś 08:05');
    expect(whenLabel(new Date(2026, 11, 1, 8, 5).toISOString(), now)).toBe('wczoraj 08:05');
    expect(whenLabel(new Date(2026, 10, 28, 8, 5).toISOString(), now)).toBe('28.11 08:05');
  });

  it('grupy dni zachowują kolejność zdarzeń', () => {
    const at = (d: number, h: number) => new Date(2026, 11, d, h).toISOString();
    const groups = groupByDay(
      [
        { at: at(2, 10), where: 'A', who: 'x', message: '1' },
        { at: at(2, 9), where: 'A', who: 'x', message: '2' },
        { at: at(1, 20), where: 'B', who: 'y', message: '3' },
      ],
      now,
    );
    expect(groups.map((g) => [g.label, g.items.map((i) => i.message)])).toEqual([
      ['Dzisiaj', ['1', '2']],
      ['Wczoraj', ['3']],
    ]);
  });
});

describe('Pulpit – pomocnicze', () => {
  it('odmiana liczebników', () => {
    expect(plural(1, 'błąd', 'błędy', 'błędów')).toBe('1 błąd');
    expect(plural(3, 'błąd', 'błędy', 'błędów')).toBe('3 błędy');
    expect(plural(5, 'błąd', 'błędy', 'błędów')).toBe('5 błędów');
    expect(plural(12, 'błąd', 'błędy', 'błędów')).toBe('12 błędów');
    expect(plural(22, 'błąd', 'błędy', 'błędów')).toBe('22 błędy');
  });

  it('tony C# na tony StatusBadge', () => {
    expect(badgeTone('error')).toBe('error');
    expect(badgeTone('neutral')).toBe('neutral');
    expect(badgeTone('info')).toBe('info');
  });
});
