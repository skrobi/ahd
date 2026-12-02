import { createContext, useCallback, useContext, useMemo, useRef, useState, type ReactNode } from 'react';
import { BridgeError } from '../../bridge/types';
import { Icon, type IconName } from '../icons';
import { Button } from './Button';

export type NotificationTone = 'ok' | 'info' | 'warning' | 'error';
export type NotificationInput = { tone: NotificationTone; title: string; message?: string };
type Item = NotificationInput & { id: number };

type Api = {
  notify: (notification: NotificationInput) => void;
  /** Błąd wywołania mostka jako powiadomienie (anulowanie – pomijane). */
  notifyError: (title: string, error: unknown) => void;
};

const NotificationContext = createContext<Api>({ notify: () => undefined, notifyError: () => undefined });
const icons: Record<NotificationTone, IconName> = { ok: 'check', info: 'info', warning: 'alert', error: 'alert' };

/** Powiadomienia w prawym dolnym rogu: potwierdzenia znikają po 5 s, błędy zostają do zamknięcia. */
export function NotificationProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<Item[]>([]);
  const sequence = useRef(0);
  const dismiss = useCallback((id: number) => setItems((list) => list.filter((item) => item.id !== id)), []);
  const notify = useCallback(
    (notification: NotificationInput) => {
      const id = ++sequence.current;
      setItems((list) => [...list.slice(-4), { ...notification, id }]);
      if (notification.tone !== 'error') setTimeout(() => dismiss(id), 5000);
    },
    [dismiss],
  );
  const notifyError = useCallback(
    (title: string, error: unknown) => {
      if (error instanceof BridgeError && error.cancelled) return;
      notify({ tone: 'error', title, message: error instanceof Error ? error.message : String(error) });
    },
    [notify],
  );
  const api = useMemo(() => ({ notify, notifyError }), [notify, notifyError]);

  return (
    <NotificationContext.Provider value={api}>
      {children}
      <div className="ui-toasts" role="region" aria-label="Powiadomienia" aria-live="polite">
        {items.map((item) => (
          <div key={item.id} className={`ui-toast ui-toast--${item.tone}`} role={item.tone === 'error' ? 'alert' : 'status'}>
            <Icon name={icons[item.tone]} style={{ color: `var(--${item.tone === 'error' ? 'crit' : item.tone === 'warning' ? 'warn' : item.tone})` }} />
            <div className="ui-toast__text">
              <div className="ui-toast__title">{item.title}</div>
              {item.message && <div className="ui-toast__message">{item.message}</div>}
            </div>
            <Button variant="ghost" size="sm" icon="x" aria-label="Zamknij powiadomienie" onClick={() => dismiss(item.id)} />
          </div>
        ))}
      </div>
    </NotificationContext.Provider>
  );
}

export function useNotify(): Api {
  return useContext(NotificationContext);
}
