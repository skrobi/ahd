import type { AcwpQuery } from '../../../bridge/contracts/acwp';

/** Wejście na ekran „Zmiany ACWP”: zakres (komórka struktury) albo uruchomienie (zakładka Przebieg); from – zakładka powrotu. */
export type AcwpEntry = {
  kind?: string | null;
  wbsElements?: string[] | null;
  costElement?: string | null;
  /** Opis zakresu (np. nazwa wiersza struktury). */
  scope?: string | null;
  pinId?: number | null;
  from: 'structure' | 'run';
};

// Zakres wejścia na program – zostaje przy powrocie na ekran (np. po przejściu do innego ekranu).
const entries = new Map<string, AcwpEntry>();
export const setAcwpEntry = (code: string, entry: AcwpEntry) => void entries.set(code, entry);
export const acwpEntry = (code: string): AcwpEntry => entries.get(code) ?? { from: 'run' };

export const KINDS = ['Hours', 'Materials', 'Materials Overhead', 'Other'] as const;
export const kindLabel: Record<string, string> = {
  Hours: 'Robocizna (Hours)', Materials: 'Materiały (Materials)', 'Materials Overhead': 'Narzut materiałowy (Materials Overhead)', Other: 'Pozostałe (Other)',
};

export function initialQuery(code: string, entry: AcwpEntry): AcwpQuery {
  return { project: code, kind: entry.kind ?? null, wbsElements: entry.wbsElements ?? null, costElement: entry.costElement ?? null, pinId: entry.pinId ?? null, mode: 'runs', onlyChanges: true };
}

const whole = new Intl.NumberFormat('pl-PL', { maximumFractionDigits: 0 });
const exact = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const compactFmt = new Intl.NumberFormat('pl-PL', { notation: 'compact', maximumFractionDigits: 1 });

export const money = (v: number | null | undefined) => (v === null || v === undefined ? '–' : whole.format(v));
export const moneyExact = (v: number | null | undefined) => (v === null || v === undefined ? '–' : exact.format(v));
export const compact = (v: number) => compactFmt.format(v);

/** Zmiana ze znakiem: +1 234 / −1 234 / 0. */
export function signed(v: number, format: (v: number) => string = money) {
  if (Math.abs(v) < 0.005) return '0';
  return `${v > 0 ? '+' : '−'}${format(Math.abs(v))}`;
}

/** Kierunek zmiany (kolor – bez oceny „dobrze / źle”: wzrost kosztu nie jest ani zielony, ani czerwony). */
export const trend = (v: number) => (Math.abs(v) < 0.005 ? 'is-flat' : v > 0 ? 'is-up' : 'is-down');

export const percent = (v: number | null) => (v === null ? 'nowy koszt' : `${v > 0 ? '+' : v < 0 ? '−' : ''}${Math.abs(v).toLocaleString('pl-PL', { maximumFractionDigits: 1 })}%`);

/** Udział pozycji w zmianie poziomu: |zmiana| ÷ suma |zmian| pozycji (0–1). */
export function shareOf(delta: number, deltas: number[]) {
  const sum = deltas.reduce((s, d) => s + Math.abs(d), 0);
  return sum === 0 ? 0 : Math.abs(delta) / sum;
}

/** Zakres osi wykresu: od min(0, minimum) do maksimum z zapasem; zero dla pustych danych. */
export function axis(values: number[]) {
  const max = Math.max(0, ...values);
  const min = Math.min(0, ...values);
  const span = max - min || 1;
  return { min, max: max + span * 0.08, span: max + span * 0.08 - min };
}
