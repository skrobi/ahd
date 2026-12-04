import { useState, type ReactNode } from 'react';
import type { ConfigSaveResult } from '../../bridge/contracts/administration';
import { Alert, Button, Modal, useNotify } from '../../ui/components';

/** Wynik zapisu konfiguracji: komunikat i błędy walidacji. */
export function SaveMessage({ result }: { result: ConfigSaveResult | string | null }) {
  if (!result) return null;
  if (typeof result === 'string') return <Alert tone="info">{result}</Alert>;
  return (
    <Alert tone={result.success ? 'ok' : 'error'} title={result.message}>
      {result.issues.length > 0 && (
        <ul className="adm-issues">
          {result.issues.map((i, k) => (
            <li key={k}>{i.element ? `${i.element}: ` : ''}{i.message}{i.level === 'warning' ? ' (ostrzeżenie)' : ''}</li>
          ))}
        </ul>
      )}
    </Alert>
  );
}

export const yesNo = (value: boolean) => (value ? 'tak' : 'nie');

/**
 * Zapis albo usunięcie z okna: busy, wynik w oknie przy błędzie; sukces – onDone (okno się zamyka, lista odświeża,
 * komunikat nad listą). Wyjątek mostka – powiadomienie.
 */
export function useConfigAction(onDone: (result: ConfigSaveResult) => void) {
  const { notifyError } = useNotify();
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ConfigSaveResult | null>(null);
  const run = async (call: () => Promise<ConfigSaveResult>) => {
    setBusy(true);
    try {
      const r = await call();
      if (r.success) onDone(r);
      else setResult(r);
    } catch (error) {
      notifyError('Nie udało się', error);
    } finally {
      setBusy(false);
    }
  };
  return { busy, result, run };
}

/** Potwierdzenie usunięcia w osobnym oknie. */
export function ConfirmDelete({ title, children, onConfirm, onClose, onDone }: {
  title: string;
  children: ReactNode;
  onConfirm: () => Promise<ConfigSaveResult>;
  onClose: () => void;
  onDone: (result: ConfigSaveResult) => void;
}) {
  const action = useConfigAction(onDone);
  return (
    <Modal open title={title} onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Anuluj</Button>
          <Button variant="danger" busy={action.busy} onClick={() => void action.run(onConfirm)}>Potwierdź usunięcie</Button>
        </>
      }>
      <div className="adm-dialog">
        {children}
        <SaveMessage result={action.result} />
      </div>
    </Modal>
  );
}

/** Akcje wiersza listy (Zmień, Historia, Usuń) – bez wyboru wiersza. */
export function RowActions({ children }: { children: ReactNode }) {
  return (
    <span className="adm-actions" onClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}>
      {children}
    </span>
  );
}

/** Komunikat ostatniej operacji nad listą (do następnej operacji). */
export function useDone(reload: () => void) {
  const [message, setMessage] = useState<ConfigSaveResult | null>(null);
  return {
    message,
    clear: () => setMessage(null),
    done: (result: ConfigSaveResult) => {
      setMessage(result);
      reload();
    },
  };
}

