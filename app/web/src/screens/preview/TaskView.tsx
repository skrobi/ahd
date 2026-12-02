import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { PreviewCompleted } from '../../bridge/contracts/preview';
import { useBridgeEvent } from '../../bridge/hooks';
import { Alert, Button, ProgressBar, StatusBadge, useNotify } from '../../ui/components';

type LogLine = { at: string; text: string };

/** Operacja w tle: start (wynik od razu), postęp i zakończenie zdarzeniami z C#, anulowanie – wzór dla Import.Run. */
export function TaskView() {
  const { notify, notifyError } = useNotify();
  const [steps, setSteps] = useState(8);
  const [failAt, setFailAt] = useState<number | null>(null);
  const [taskId, setTaskId] = useState<string | null>(null);
  const [progress, setProgress] = useState<{ step: number; steps: number; message: string } | null>(null);
  const [result, setResult] = useState<PreviewCompleted | null>(null);
  const [log, setLog] = useState<LogLine[]>([]);
  const [starting, setStarting] = useState(false);

  const add = (text: string) => setLog((lines) => [{ at: new Date().toLocaleTimeString('pl-PL'), text }, ...lines].slice(0, 50));

  useBridgeEvent('Preview.Progress', (p) => {
    if (p.taskId !== taskId) return;
    setProgress(p);
    add(`Preview.Progress: ${p.message}`);
  });
  const finish = (event: 'Preview.Completed' | 'Preview.Error') => (p: PreviewCompleted) => {
    if (p.taskId !== taskId) return;
    setTaskId(null);
    setResult(p);
    add(`${event}: ${p.message}`);
    notify({ tone: p.ok ? 'ok' : p.cancelled ? 'warning' : 'error', title: p.ok ? 'Operacja zakończona' : p.cancelled ? 'Operacja anulowana' : 'Operacja przerwana błędem', message: p.message });
  };
  useBridgeEvent('Preview.Completed', finish('Preview.Completed'));
  useBridgeEvent('Preview.Error', finish('Preview.Error'));

  const start = async () => {
    setStarting(true);
    setResult(null);
    setProgress(null);
    try {
      const ref = await bridge().call('Preview.StartTask', { steps, failAtStep: failAt });
      setTaskId(ref.taskId);
      add(`Preview.StartTask → ${ref.taskId}`);
    } catch (error) {
      notifyError('Nie można uruchomić operacji', error);
    } finally {
      setStarting(false);
    }
  };

  const cancel = async () => {
    if (!taskId) return;
    const cancelled = await bridge().call('Preview.CancelTask', { taskId }).catch(() => false);
    add(`Preview.CancelTask → ${cancelled}`);
  };

  return (
    <div className="ui-stack">
      <section className="ui-card ui-card__body">
        <h2>Operacja w tle ze zdarzeniami</h2>
        <div className="ui-row" style={{ marginBottom: 14 }}>
          <label className="ui-row">
            Kroki
            <input className="ui-input" type="number" min={1} max={50} value={steps} style={{ width: 80 }} disabled={!!taskId}
              onChange={(e) => setSteps(Math.min(50, Math.max(1, Number(e.target.value) || 1)))} />
          </label>
          <label className="ui-row">
            Błąd w kroku
            <select className="ui-input" style={{ width: 110 }} value={failAt ?? ''} disabled={!!taskId}
              onChange={(e) => setFailAt(e.target.value ? Number(e.target.value) : null)}>
              <option value="">bez błędu</option>
              {Array.from({ length: steps }, (_, i) => i + 1).map((n) => (
                <option key={n} value={n}>{n}</option>
              ))}
            </select>
          </label>
          <Button variant="primary" icon="play" onClick={start} busy={starting} disabled={!!taskId}>Uruchom</Button>
          <Button variant="danger" icon="stop" onClick={cancel} disabled={!taskId}>Anuluj</Button>
          <Button onClick={start} disabled={!taskId}>Uruchom drugi raz (błąd „Busy”)</Button>
        </div>
        {(taskId || progress) && (
          <div className="ui-stack" style={{ gap: 6, marginBottom: 12 }}>
            <div className="ui-row">
              {taskId ? <StatusBadge tone="running" label="Trwa" /> : null}
              <span>{progress?.message ?? 'Uruchamianie…'}</span>
            </div>
            <ProgressBar label="Postęp operacji" value={progress ? progress.step / progress.steps : undefined} />
          </div>
        )}
        {result && (
          <Alert tone={result.ok ? 'ok' : result.cancelled ? 'warning' : 'error'} title={result.ok ? 'Zakończono' : result.cancelled ? 'Anulowano' : 'Błąd'}>
            {result.message}
          </Alert>
        )}
      </section>
      <section className="ui-card ui-card__body">
        <h2>Zdarzenia</h2>
        {log.length === 0 ? (
          <p className="muted" style={{ margin: 0 }}>Uruchom operację – tu pojawią się wywołania i zdarzenia mostka.</p>
        ) : (
          <ol className="mono" style={{ margin: 0, paddingLeft: 0, listStyle: 'none', fontSize: 12 }}>
            {log.map((line, index) => (
              <li key={index}>
                <span className="muted">{line.at}</span> {line.text}
              </li>
            ))}
          </ol>
        )}
      </section>
    </div>
  );
}
