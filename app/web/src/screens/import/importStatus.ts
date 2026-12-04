// Statusy importu jako tony i etykiety (testy: importStatus.test.ts). Teksty statusów – C#: FileDecisions,
// ImportBatchStatus, ImportService (WillImport, WillSkip, etapy 1/4–4/4).
import type { Tone } from '../../ui/components';

export const Decisions = {
  imported: 'zaimportowany',
  skipped: 'pominięty',
  duplicate: 'duplikat',
  unrecognized: 'nierozpoznany',
  error: 'błąd',
  withdrawn: 'wycofany',
} as const;

export type FileStage = 'toImport' | 'toSkip' | 'unrecognized' | 'running' | 'imported' | 'skipped' | 'duplicate' | 'error' | 'withdrawn' | 'cancelled' | 'other';

/** Status pliku na liście (uwaga ze sprawdzenia albo status w trakcie / po imporcie) → etap. */
export function fileStage(status: string): FileStage {
  const s = status.toLowerCase();
  if (s.startsWith('zostanie zaimportowany')) return 'toImport';
  if (s.startsWith('zostanie pominięty')) return 'toSkip';
  if (s.startsWith(Decisions.imported)) return 'imported';
  if (s.startsWith(Decisions.skipped)) return 'skipped';
  if (s.startsWith(Decisions.duplicate)) return 'duplicate';
  if (s.startsWith(Decisions.unrecognized)) return 'unrecognized';
  if (s.startsWith(Decisions.error)) return 'error';
  if (s.startsWith(Decisions.withdrawn)) return 'withdrawn';
  if (s.startsWith('przerwany')) return 'cancelled';
  if (/^[1-4]\/4/.test(s)) return 'running';
  return 'other';
}

export const stageView: Record<FileStage, { tone: Tone; label: string }> = {
  toImport: { tone: 'info', label: 'Do importu' },
  toSkip: { tone: 'neutral', label: 'Bez zmian' },
  unrecognized: { tone: 'stale', label: 'Nierozpoznany' },
  running: { tone: 'running', label: 'W toku' },
  imported: { tone: 'ok', label: 'Zaimportowany' },
  skipped: { tone: 'neutral', label: 'Pominięty' },
  duplicate: { tone: 'neutral', label: 'Duplikat' },
  error: { tone: 'error', label: 'Błąd' },
  withdrawn: { tone: 'warning', label: 'Wycofany' },
  cancelled: { tone: 'warning', label: 'Przerwany' },
  other: { tone: 'neutral', label: 'Inny' },
};

/** Etapy kończące plik w imporcie (licznik postępu). */
export const finalStages: ReadonlySet<FileStage> = new Set(['imported', 'skipped', 'duplicate', 'unrecognized', 'error', 'withdrawn', 'cancelled']);

/** Opis statusu bez nazwy decyzji: „zaimportowany – 120 wierszy” → „120 wierszy”. */
export function statusDetail(status: string): string {
  const dash = status.indexOf(' – ');
  return dash >= 0 && fileStage(status) !== 'running' ? status.slice(dash + 3) : status;
}

export type BatchKind = 'ok' | 'errors' | 'cancelled' | 'running';

/** Status importu w historii → rodzaj (filtr) i ton. */
export function batchKind(status: string): BatchKind {
  const s = status.toLowerCase();
  if (s === 'w toku') return 'running';
  if (s.startsWith('przerwany')) return 'cancelled';
  if (s.includes('błęd') || s.startsWith('wycofany')) return 'errors';
  return 'ok';
}

export const batchView: Record<BatchKind, { tone: Tone; label: string }> = {
  ok: { tone: 'ok', label: 'Zakończony' },
  errors: { tone: 'error', label: 'Z błędami' },
  cancelled: { tone: 'warning', label: 'Przerwany' },
  running: { tone: 'running', label: 'W toku' },
};

export const decisionView: Record<string, { tone: Tone; label: string }> = {
  [Decisions.imported]: { tone: 'ok', label: 'Zaimportowany' },
  [Decisions.skipped]: { tone: 'neutral', label: 'Pominięty' },
  [Decisions.duplicate]: { tone: 'neutral', label: 'Duplikat' },
  [Decisions.unrecognized]: { tone: 'stale', label: 'Nierozpoznany' },
  [Decisions.error]: { tone: 'error', label: 'Błąd' },
};

/** Rozmiar pliku: 950 B, 12,4 KB, 85,3 MB. */
export function formatSize(bytes: number | null | undefined): string {
  if (bytes === null || bytes === undefined) return '–';
  if (bytes < 1024) return `${bytes} B`;
  const units = ['KB', 'MB', 'GB'];
  let value = bytes / 1024;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }
  return `${value.toLocaleString('pl-PL', { maximumFractionDigits: 1 })} ${units[unit]}`;
}

/** Czas trwania importu w sekundach (null – trwa). */
export function durationSeconds(startedAt: string, finishedAt: string | null): number | null {
  if (!finishedAt) return null;
  return Math.max(0, (Date.parse(finishedAt) - Date.parse(startedAt)) / 1000);
}

/** Liczba plików importu bez plików spoza maski definicji (ekran ich nie pokazuje; w bazie są liczone). */
export function visibleFiles(batch: { files: number; unrecognized: number }): number {
  return Math.max(0, batch.files - batch.unrecognized);
}
