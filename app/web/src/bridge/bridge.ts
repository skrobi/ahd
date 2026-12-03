import type { EventName, MethodName, ParamsOf, PayloadOf, ResultOf } from './contracts';
import { BridgeError, ErrorCodes, type BridgeIncoming, type BridgeOutgoing, type Transport } from './types';

export type CallOptions = {
  /** Anulowanie wywołania (np. opuszczenie ekranu) – C# dostaje „cancel”, wynik: BridgeError Cancelled. */
  signal?: AbortSignal;
  /** Limit czasu odpowiedzi (domyślnie 60 s); długie operacje zwracają wynik od razu i raportują zdarzeniami. */
  timeoutMs?: number;
};

type Pending = {
  method: string;
  started: number;
  resolve: (value: unknown) => void;
  reject: (error: BridgeError) => void;
  dispose: () => void;
};

type CallArgs<M extends MethodName> = ParamsOf<M> extends void
  ? [params?: undefined, options?: CallOptions]
  : [params: ParamsOf<M>, options?: CallOptions];

const DEFAULT_TIMEOUT_MS = 60_000;

/** Ekran powłoki (menu modułów, metody Shell.*) – ScreenDispatcher.ShellScreen w C#. */
export const SHELL_SCREEN = 'shell';

/**
 * Klient mostka: wywołania metod C# (biała lista – contracts.ts) i zdarzenia z C#. Każde wywołanie ma identyfikator,
 * limit czasu i może być anulowane. Błędy wywołań trafiają do logu aplikacji (App.Log) – patrz logError.
 * screen – moduł aktywnego ekranu (powłoka, src/shell/modules.ts): wywołanie trafia do jego metod w C# (Shell.* – do powłoki),
 * zdarzenie modułu – tylko do ekranu tego modułu. Bez screen (testy) – koperty bez klucza modułu.
 */
export class Bridge {
  private sequence = 0;
  private readonly pending = new Map<string, Pending>();
  private readonly listeners = new Map<string, Set<(payload: unknown) => void>>();

  constructor(
    private readonly transport: Transport,
    private readonly screen?: () => string,
  ) {
    transport.subscribe((message) => this.receive(message));
  }

  private screenFor(method: string): string | undefined {
    if (!this.screen) return undefined;
    return method.startsWith('Shell.') ? SHELL_SCREEN : this.screen();
  }

  get transportName(): string {
    return this.transport.name;
  }

  call<M extends MethodName>(method: M, ...[params, options]: CallArgs<M>): Promise<ResultOf<M>> {
    const id = `r${++this.sequence}`;
    const screen = this.screenFor(method);
    const signal = options?.signal;
    if (signal?.aborted) return Promise.reject(new BridgeError(ErrorCodes.Cancelled, 'Anulowano', method));

    return new Promise<ResultOf<M>>((resolve, reject) => {
      const timeout = setTimeout(() => {
        this.settle(id)?.reject(new BridgeError(ErrorCodes.Timeout, `Brak odpowiedzi aplikacji (${method})`, method));
        this.post(screen ? { kind: 'cancel', id, screen } : { kind: 'cancel', id });
      }, options?.timeoutMs ?? DEFAULT_TIMEOUT_MS);
      const onAbort = () => {
        this.settle(id)?.reject(new BridgeError(ErrorCodes.Cancelled, 'Anulowano', method));
        this.post(screen ? { kind: 'cancel', id, screen } : { kind: 'cancel', id });
      };
      signal?.addEventListener('abort', onAbort, { once: true });

      this.pending.set(id, {
        method,
        started: performance.now(),
        resolve: resolve as (value: unknown) => void,
        reject,
        dispose: () => {
          clearTimeout(timeout);
          signal?.removeEventListener('abort', onAbort);
        },
      });
      this.post(screen ? { kind: 'request', id, screen, method, params: params ?? null } : { kind: 'request', id, method, params: params ?? null });
    });
  }

  /** Subskrypcja zdarzenia z C#; zwraca funkcję wyrejestrowania. */
  on<E extends EventName>(event: E, handler: (payload: PayloadOf<E>) => void): () => void {
    let set = this.listeners.get(event);
    if (!set) this.listeners.set(event, (set = new Set()));
    const wrapped = handler as (payload: unknown) => void;
    set.add(wrapped);
    return () => set.delete(wrapped);
  }

  /** Liczba trwających wywołań (diagnostyka, testy). */
  get pendingCount(): number {
    return this.pending.size;
  }

  private post(message: BridgeOutgoing): void {
    this.transport.send(JSON.stringify(message));
  }

  private settle(id: string): Pending | undefined {
    const entry = this.pending.get(id);
    if (!entry) return undefined;
    this.pending.delete(id);
    entry.dispose();
    return entry;
  }

  private receive(raw: string): void {
    let message: BridgeIncoming;
    try {
      message = JSON.parse(raw) as BridgeIncoming;
    } catch {
      console.warn('[bridge] niepoprawna wiadomość', raw);
      return;
    }
    if (message.kind === 'event') {
      // Zdarzenie innego modułu niż aktywny ekran (np. zakończony przebieg, gdy otwarty jest Pulpit) – ekran odświeży się po wejściu.
      if (this.screen && message.screen && message.screen !== SHELL_SCREEN && message.screen !== this.screen()) return;
      this.listeners.get(message.event)?.forEach((listener) => {
        try {
          listener(message.payload);
        } catch (error) {
          logError(`Obsługa zdarzenia ${message.event}`, error);
        }
      });
      return;
    }
    if (message.kind !== 'response') return;
    const entry = this.settle(message.id);
    if (!entry) return; // spóźniona odpowiedź po anulowaniu / limicie czasu
    const ms = Math.round(performance.now() - entry.started);
    if (message.ok) {
      if (import.meta.env.DEV) console.debug(`[bridge] ${entry.method} ok ${ms} ms`);
      entry.resolve(message.result);
    } else {
      if (import.meta.env.DEV) console.debug(`[bridge] ${entry.method} ${message.error.code} ${ms} ms`);
      entry.reject(new BridgeError(message.error.code, message.error.message, entry.method));
    }
  }
}

let current: Bridge | undefined;

/** Mostek aplikacji – ustawiany raz przy starcie (main.tsx). */
export function setBridge(bridge: Bridge): void {
  current = bridge;
}

export function bridge(): Bridge {
  if (!current) throw new Error('Mostek nie został zainicjowany');
  return current;
}

/** Błąd ekranu do logu aplikacji (logs/pzl-ev-*.log) – bez zapętlenia, gdy log jest niedostępny. */
export function logError(context: string, error: unknown): void {
  const message = error instanceof Error ? `${context}: ${error.message}` : `${context}: ${String(error)}`;
  const detail = error instanceof Error ? (error.stack ?? null) : null;
  console.error(message, error);
  if (error instanceof BridgeError && error.cancelled) return;
  current?.call('App.Log', { level: 'error', message, detail }).catch(() => undefined);
}
