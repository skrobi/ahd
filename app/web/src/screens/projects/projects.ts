// Stan ostatniego przebiegu programu na liście (testy: projects.test.ts). Statusy – C#: RunStatuses (Shared/Models/Db/RunRows.cs).
import type { ProjectRun } from '../../bridge/contracts/projects';
import type { Tone } from '../../ui/components';

export type RunState = 'none' | 'running' | 'error' | 'action' | 'warning' | 'ok';

export function runState(run: ProjectRun | null): RunState {
  if (!run) return 'none';
  if (run.running) return 'running';
  const status = run.status.toLowerCase();
  if (run.errors > 0 || status.startsWith('przerwany') || status.startsWith('zatrzymany')) return 'error';
  if (status === 'wymaga akcji') return 'action';
  if (run.warnings > 0) return 'warning';
  return 'ok';
}

export const runStateView: Record<RunState, { tone: Tone; label: string }> = {
  none: { tone: 'neutral', label: 'Brak przebiegów' },
  running: { tone: 'running', label: 'W toku' },
  error: { tone: 'error', label: 'Błędy' },
  action: { tone: 'info', label: 'Wymaga akcji' },
  warning: { tone: 'warning', label: 'Ostrzeżenia' },
  ok: { tone: 'ok', label: 'Bez problemów' },
};

/** Kolejność „najpierw to, co wymaga uwagi” – domyślne sortowanie listy. */
export const attentionRank: Record<RunState, number> = { error: 0, action: 1, running: 2, warning: 3, ok: 4, none: 5 };

/** Opis uruchomienia bez stanu: „2026-T48 #4 – zakończony z błędami” → „2026-T48 #4”. */
export function runName(run: ProjectRun): string {
  const dash = run.label.indexOf(' – ');
  return dash >= 0 ? run.label.slice(0, dash) : run.label;
}
