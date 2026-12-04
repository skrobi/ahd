import type { PreviewRow, PreviewStatus } from '../contracts/preview';
import { delay, MockError, type MockHandler } from './mockTransport';

// Te same dane co PreviewApi.Rows() w C#.
function rows(): PreviewRow[] {
  const sources = ['ACTUALS', 'CES_COSTS', 'P1S_STRUCT', 'PROGRESS', 'BUDGET'];
  const users = ['jkowalski', 'anowak', 'pwisniewska', 'mzielinski'];
  const start = Date.parse('2026-11-30T06:00:00+01:00');
  return Array.from({ length: 137 }, (_, index) => {
    const i = index + 1;
    const status: PreviewStatus = i % 11 === 0 ? 'error' : i % 7 === 0 ? 'warning' : i === 137 ? 'running' : 'ok';
    return {
      id: i,
      name: `Import ${1000 + i}`,
      source: sources[i % sources.length]!,
      status,
      rows: (i * 7919) % 250_000,
      startedAt: new Date(start - i * 5 * 3_600_000).toISOString(),
      user: users[i % users.length]!,
    };
  });
}

let running: { id: string; controller: AbortController } | undefined;
let sequence = 0;

export const previewMocks: Record<string, MockHandler> = {
  'Preview.GetRows': () => rows(),
  'Preview.StartTask': (params, emit) => {
    const { steps, failAtStep } = params as { steps: number; failAtStep?: number | null };
    if (steps < 1 || steps > 50) throw new MockError('InvalidParams', 'Liczba kroków 1–50');
    if (running) throw new MockError('Busy', 'Operacja demonstracyjna już trwa – poczekaj albo ją anuluj.');
    const id = `demo-${++sequence}`;
    const controller = new AbortController();
    running = { id, controller };
    void (async () => {
      try {
        for (let step = 1; step <= steps; step++) {
          await delay(400, controller.signal);
          if (step === failAtStep) throw new MockError('Demo', `Krok ${step}: przykładowy błąd w trakcie operacji`);
          emit('Preview.Progress', { taskId: id, step, steps, message: `Krok ${step} z ${steps}` });
        }
        emit('Preview.Completed', { taskId: id, ok: true, cancelled: false, message: `Zakończono ${steps} kroków` });
      } catch (error) {
        const cancelled = error instanceof MockError && error.code === 'Cancelled';
        emit('Preview.Error', { taskId: id, ok: false, cancelled, message: cancelled ? 'Anulowano' : (error as Error).message });
      } finally {
        running = undefined;
      }
    })();
    return { taskId: id };
  },
  'Preview.CancelTask': (params) => {
    const { taskId } = params as { taskId: string };
    if (!running || running.id !== taskId) return false;
    running.controller.abort();
    return true;
  },
  'Preview.Fail': () => {
    throw new MockError('DemoError', 'Przykładowy błąd z C# – tak ekran pokazuje błąd oczekiwany (np. brak dostępu do źródła).');
  },
};
