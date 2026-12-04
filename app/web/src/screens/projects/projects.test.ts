import { describe, expect, it } from 'vitest';
import type { ProjectRun } from '../../bridge/contracts/projects';
import { runName, runState } from './projects';

const run = (status: string, errors = 0, warnings = 0, running = false): ProjectRun => ({
  label: `2026-T48 #4 – ${status}`, status, startedAt: '', finishedAt: null, errors, warnings, summary: null, running,
});

describe('Programy – stan przebiegu', () => {
  it('klasyfikuje stany', () => {
    expect(runState(null)).toBe('none');
    expect(runState(run('w toku', 0, 0, true))).toBe('running');
    expect(runState(run('zakończony z błędami', 3))).toBe('error');
    expect(runState(run('przerwany błędem'))).toBe('error');
    expect(runState(run('zatrzymany – błąd'))).toBe('error');
    expect(runState(run('wymaga akcji', 0, 1))).toBe('action');
    expect(runState(run('zakończony z ostrzeżeniami', 0, 2))).toBe('warning');
    expect(runState(run('zakończony'))).toBe('ok');
  });

  it('nazwa uruchomienia bez stanu', () => {
    expect(runName(run('zakończony z błędami'))).toBe('2026-T48 #4');
  });
});
