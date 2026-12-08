import type { RunCamLine, RunCamLineEdit } from '../../../bridge/contracts/runDetails';
import { edit, formatPl, type YearRow } from '../../cam/form';

// „Popraw i zatwierdź” w panelu Zatwierdzanie ETC: wartości lat estymacji CAM-a poprawiane przez Finanse (wpis jak w formularzu CAM –
// liczba po polsku, ≥ 0); do zapisu idą tylko zmienione lata.

export type CorrectionRow = YearRow & { kind: RunCamLine['kind']; label: string; original: number };

/** Godziny – bez miejsc po przecinku, kwoty – 2. */
export const decimalsOf = (kind: RunCamLine['kind']) => (kind === 'H' ? 0 : 2);

export const toCorrection = (lines: RunCamLine[]): CorrectionRow[] =>
  lines.map((l) => ({ kind: l.kind, label: l.label, year: l.year, proposal: l.proposal, text: formatPl(l.value, decimalsOf(l.kind)), value: l.value, error: null, original: l.value }));

/** Wpis wartości roku (pusty – 0; nie-liczba albo ujemna – błąd, wartość bez zmiany). */
export const editRow = (row: CorrectionRow, text: string): CorrectionRow => ({ ...row, ...edit(row, text) });

/** Zmienione lata (bez błędów) do decyzji „correct”. */
export const changedLines = (rows: CorrectionRow[]): RunCamLineEdit[] =>
  rows.filter((r) => r.error === null && r.value !== r.original).map((r) => ({ kind: r.kind, year: r.year, value: r.value }));

export const hasErrors = (rows: CorrectionRow[]) => rows.some((r) => r.error !== null);
