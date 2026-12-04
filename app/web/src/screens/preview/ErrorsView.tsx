import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { MethodName } from '../../bridge/contracts';
import { BridgeError } from '../../bridge/types';
import { Alert, Button, ErrorBoundary, useNotify } from '../../ui/components';

function Broken(): never {
  throw new Error('Przykładowy błąd renderowania komponentu');
}

/** Ścieżki błędów: błąd oczekiwany z C#, metoda spoza białej listy, limit czasu, błąd renderowania. */
export function ErrorsView() {
  const { notifyError } = useNotify();
  const [last, setLast] = useState<BridgeError | null>(null);
  const [broken, setBroken] = useState(false);

  const run = async (title: string, call: () => Promise<unknown>) => {
    try {
      await call();
    } catch (error) {
      if (error instanceof BridgeError) setLast(error);
      notifyError(title, error);
    }
  };

  return (
    <div className="ui-stack">
      <section className="ui-card ui-card__body">
        <h2>Błędy wywołań mostka</h2>
        <div className="ui-row" style={{ marginBottom: 12 }}>
          <Button onClick={() => run('Błąd oczekiwany', () => bridge().call('Preview.Fail'))}>Błąd oczekiwany z C#</Button>
          <Button onClick={() => run('Metoda spoza białej listy', () => bridge().call('Sql.Execute' as MethodName))}>Metoda niedozwolona</Button>
          <Button onClick={() => run('Limit czasu', () => bridge().call('App.GetInfo', undefined, { timeoutMs: 1 }))}>Limit czasu</Button>
          <Button onClick={() => run('Niepoprawne parametry', () => bridge().call('Preview.StartTask', { steps: 0 }))}>Niepoprawne parametry</Button>
        </div>
        {last && (
          <Alert tone="error" title={`${last.method}: ${last.code}`}>
            {last.message}
          </Alert>
        )}
      </section>
      <section className="ui-card ui-card__body">
        <h2>Błąd renderowania</h2>
        <p className="muted" style={{ marginTop: 0 }}>Błąd komponentu nie wyłącza ekranu: widok pokazuje komunikat, a szczegóły trafiają do logu aplikacji (App.Log).</p>
        <ErrorBoundary key={String(broken)}>
          {broken ? <Broken /> : <Button variant="danger" onClick={() => setBroken(true)}>Wywołaj błąd komponentu</Button>}
        </ErrorBoundary>
        {broken && <Button style={{ marginTop: 8 }} onClick={() => setBroken(false)}>Przywróć</Button>}
      </section>
    </div>
  );
}
