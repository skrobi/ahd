import type { CamLine } from '../../bridge/contracts/cam';
import { parseNumber } from '../projects/structure/model';

// Formularz estymacji WP (dotąd EstimateEditorViewModel WPF): wiersz roku z wartością jako tekst (liczba po polsku), błąd, różnica do propozycji;
// prognozowany koniec w późniejszym roku – dochodzą wiersze lat (bez propozycji, 0). Wyliczenia „Co trafi do Finansów” – C# (Cam.Calculate).

export type YearRow = { year: number; proposal: number | null; text: string; value: number; error: string | null };

const formats = new Map<number, Intl.NumberFormat>();

/** Liczba po polsku z separatorem tysięcy i stałą liczbą miejsc po przecinku (jak PolishNumber.ToDisplay). */
export function formatPl(value: number, decimals: number): string {
  let f = formats.get(decimals);
  if (!f) {
    f = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: decimals, maximumFractionDigits: decimals, useGrouping: 'always' } as unknown as Intl.NumberFormatOptions);
    formats.set(decimals, f);
  }
  return f.format(value);
}

export const decimalsOf = (kind: 'hours' | 'materials' | 'overheads' | 'others') => (kind === 'hours' ? 0 : 2);

export const toRows = (lines: CamLine[], decimals: number): YearRow[] =>
  lines.map((l) => ({ year: l.year, proposal: l.proposal, text: formatPl(l.value, decimals), value: l.value, error: null }));

/** Wpis wartości: pusty – 0; nie-liczba albo ujemna – poprzednia wartość zostaje, błąd „liczba ≥ 0”. */
export function edit(row: YearRow, text: string): YearRow {
  const parsed = parseNumber(text.trim() === '' ? '0' : text);
  const value = parsed === null || parsed === '' ? NaN : Number(parsed.replace(',', '.'));
  return Number.isFinite(value) && value >= 0 ? { ...row, text, value, error: null } : { ...row, text, error: 'liczba ≥ 0' };
}

export function diffText(row: YearRow, decimals: number): string {
  const diff = row.value - (row.proposal ?? 0);
  return diff === 0 ? '0' : (diff > 0 ? '+' : '') + formatPl(diff, decimals);
}

/** Wiersze lat do roku prognozowanego końca (nowe – bez propozycji, 0). */
export function addYears(rows: YearRow[], lastYear: number, decimals: number): YearRow[] {
  const next = [...rows];
  for (let year = rows.length === 0 ? lastYear : rows[rows.length - 1]!.year + 1; year <= lastYear; year++)
    next.push({ year, proposal: null, text: formatPl(0, decimals), value: 0, error: null });
  return next;
}

export const toLines = (rows: YearRow[]): CamLine[] => rows.map((r) => ({ year: r.year, proposal: r.proposal, value: r.value }));
