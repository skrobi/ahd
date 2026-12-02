import { useCallback, useEffect, useRef, useState } from 'react';
import { bridge } from './bridge';
import type { EventName, MethodName, ParamsOf, PayloadOf, ResultOf } from './contracts';
import { BridgeError } from './types';

export type QueryState<T> = {
  data: T | undefined;
  error: BridgeError | undefined;
  loading: boolean;
  reload: () => void;
};

/**
 * Odczyt danych przez mostek z anulowaniem przy zmianie parametrów i opuszczeniu ekranu. Parametry porównywane
 * przez JSON – można podawać literał obiektu.
 */
export function useBridgeQuery<M extends MethodName>(method: M, params?: ParamsOf<M>): QueryState<ResultOf<M>> {
  const [data, setData] = useState<ResultOf<M>>();
  const [error, setError] = useState<BridgeError>();
  const [loading, setLoading] = useState(true);
  const [version, setVersion] = useState(0);
  const key = JSON.stringify(params ?? null);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError(undefined);
    const client = bridge();
    const call = client.call.bind(client) as (m: M, p: unknown, o: { signal: AbortSignal }) => Promise<ResultOf<M>>;
    call(method, JSON.parse(key) as unknown, { signal: controller.signal })
      .then((result) => {
        setData(result);
        setLoading(false);
      })
      .catch((reason: unknown) => {
        if (controller.signal.aborted) return;
        setError(reason instanceof BridgeError ? reason : new BridgeError('Internal', String(reason), method));
        setLoading(false);
      });
    return () => controller.abort();
  }, [method, key, version]);

  const reload = useCallback(() => setVersion((v) => v + 1), []);
  return { data, error, loading, reload };
}

/** Subskrypcja zdarzenia z C# na czas życia komponentu (najnowsza wersja funkcji obsługi). */
export function useBridgeEvent<E extends EventName>(event: E, handler: (payload: PayloadOf<E>) => void): void {
  const ref = useRef(handler);
  ref.current = handler;
  useEffect(() => bridge().on(event, (payload) => ref.current(payload)), [event]);
}
