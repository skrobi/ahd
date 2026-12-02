import type { Transport } from '../types';

/** Atrapa metody: parametry → wynik; emit – zdarzenie do ekranu; signal – anulowanie przez ekran. */
export type MockHandler = (params: unknown, emit: (event: string, payload: unknown) => void, signal: AbortSignal) => unknown;

export class MockError extends Error {
  constructor(
    readonly code: string,
    message: string,
  ) {
    super(message);
  }
}

/**
 * Atrapa C# w przeglądarce (npm run dev bez PZL-EV.exe) – tylko do pracy nad wyglądem; nie wchodzi do budowy
 * produkcyjnej (main.tsx ładuje ją wyłącznie w trybie DEV). Odpowiada z opóźnieniem jak prawdziwy mostek.
 */
export function mockTransport(handlers: Record<string, MockHandler>, latencyMs = 250): Transport {
  let receiver: (message: string) => void = () => undefined;
  const running = new Map<string, AbortController>();
  const emit = (event: string, payload: unknown) => receiver(JSON.stringify({ kind: 'event', event, payload }));

  return {
    name: 'Atrapa (przeglądarka)',
    subscribe: (handler) => {
      receiver = handler;
    },
    send: (raw) => {
      const message = JSON.parse(raw) as { kind: string; id: string; method?: string; params?: unknown };
      if (message.kind === 'cancel') {
        running.get(message.id)?.abort();
        return;
      }
      const controller = new AbortController();
      running.set(message.id, controller);
      const reply = (body: object) => {
        running.delete(message.id);
        receiver(JSON.stringify({ kind: 'response', id: message.id, ...body }));
      };
      setTimeout(async () => {
        const handler = handlers[message.method ?? ''];
        if (!handler) return reply({ ok: false, error: { code: 'UnknownMethod', message: `Metoda ${message.method} nie jest dostępna na tym ekranie` } });
        try {
          const result = await handler(message.params, emit, controller.signal);
          if (controller.signal.aborted) return reply({ ok: false, error: { code: 'Cancelled', message: 'Anulowano' } });
          reply({ ok: true, result: result ?? null });
        } catch (error) {
          const code = error instanceof MockError ? error.code : 'Internal';
          reply({ ok: false, error: { code, message: error instanceof Error ? error.message : String(error) } });
        }
      }, latencyMs);
    },
  };
}

export const delay = (ms: number, signal?: AbortSignal) =>
  new Promise<void>((resolve, reject) => {
    const timer = setTimeout(resolve, ms);
    signal?.addEventListener('abort', () => {
      clearTimeout(timer);
      reject(new MockError('Cancelled', 'Anulowano'));
    });
  });
