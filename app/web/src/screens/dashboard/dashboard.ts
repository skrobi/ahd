// Logika widoku Pulpitu niezależna od Reacta (testy: dashboard.test.ts).
import type { DashboardEvent, DashboardTone } from '../../bridge/contracts/dashboard';
import type { Tone } from '../../ui/components';

/** Ton z C# → StatusBadge. */
export function badgeTone(tone: DashboardTone): Tone {
  return tone === 'error' ? 'error' : tone === 'warning' ? 'warning' : tone === 'ok' ? 'ok' : tone === 'info' ? 'info' : 'neutral';
}

/** Klucz dnia w strefie lokalnej (RRRR-MM-DD). */
export function dayKey(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

/** Nazwa dnia: „Dzisiaj”, „Wczoraj”, w ostatnim tygodniu „poniedziałek 30.11”, starsze – „30.11.2026”. */
export function dayLabel(date: Date, now: Date): string {
  const start = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const days = Math.round((start(now) - start(date)) / 86_400_000);
  if (days === 0) return 'Dzisiaj';
  if (days === 1) return 'Wczoraj';
  const short = date.toLocaleDateString('pl-PL', { day: '2-digit', month: '2-digit' });
  if (days > 1 && days < 7) return `${date.toLocaleDateString('pl-PL', { weekday: 'long' })} ${short}`;
  return date.toLocaleDateString('pl-PL', { day: '2-digit', month: '2-digit', year: 'numeric' });
}

/** Czas zdarzenia w liście: dzisiaj – godzina, wcześniej – dzień i godzina. */
export function whenLabel(iso: string, now: Date): string {
  const date = new Date(iso);
  const time = date.toLocaleTimeString('pl-PL', { hour: '2-digit', minute: '2-digit' });
  const label = dayLabel(date, now);
  return label === 'Dzisiaj' ? `dziś ${time}` : label === 'Wczoraj' ? `wczoraj ${time}` : `${date.toLocaleDateString('pl-PL', { day: '2-digit', month: '2-digit' })} ${time}`;
}

export type DayGroup<T> = { key: string; label: string; items: T[] };

/** Zdarzenia (od najnowszego) w grupach dni, kolejność zachowana. */
export function groupByDay(events: readonly DashboardEvent[], now: Date): DayGroup<DashboardEvent>[] {
  const groups: DayGroup<DashboardEvent>[] = [];
  for (const event of events) {
    const date = new Date(event.at);
    const key = dayKey(date);
    let group = groups[groups.length - 1];
    if (!group || group.key !== key) groups.push((group = { key, label: dayLabel(date, now), items: [] }));
    group.items.push(event);
  }
  return groups;
}

/** „1 błąd”, „3 błędy”, „5 błędów” – liczba z odmianą. */
export function plural(n: number, one: string, few: string, many: string): string {
  const mod10 = n % 10;
  const mod100 = n % 100;
  const word = n === 1 ? one : mod10 >= 2 && mod10 <= 4 && !(mod100 >= 12 && mod100 <= 14) ? few : many;
  return `${n} ${word}`;
}
