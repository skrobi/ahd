import { useEffect, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { CamTask } from '../../bridge/contracts/cam';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button } from '../../ui/components';
import { formatPl } from './form';
import { editDate, editPercent, groups, taskChanges, taskErrors, toggleDone, toTaskRows, wpPercent, type TaskRow } from './tasks';

/** Dzisiejsza data lokalna RRRR-MM-DD (Actual Finish odhaczonego zadania). */
const todayIso = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

/**
 * Zadania WP w formularzu estymacji (docs/performance-objectives.md, rozdz. 4.2b): CAM odhacza zadania jako zrealizowane albo wpisuje
 * % częściowy i daty rzeczywiste; zaawansowanie z zadań liczone na bieżąco. Zapis osobnym przyciskiem („Zapisz postęp zadań” – Cam.SaveTasks),
 * niezależnie od statusu estymacji. Nazwy, wagi i nowe zadania – Struktura programu. WP bez zadań – sekcji nie ma.
 * onPercent – zaawansowanie WP z zadań (podpowiedź godzin), onDirty – niezapisane zmiany (pytanie przy zamknięciu formularza).
 */
export function TasksSection({ cam, project, wp, onPercent, onDirty }: {
  cam: string;
  project: string;
  wp: string;
  onPercent: (percent: number | null, bacHours: number) => void;
  onDirty: (dirty: boolean) => void;
}) {
  const q = useBridgeQuery('Cam.Tasks', { cam, project, wp });
  const [saved, setSaved] = useState<CamTask[]>([]);
  const [rows, setRows] = useState<TaskRow[]>([]);
  const [bacHours, setBacHours] = useState(0);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);

  useEffect(() => {
    if (!q.data) return;
    setSaved(q.data.tasks);
    setRows(toTaskRows(q.data.tasks));
    setBacHours(q.data.bacHours);
  }, [q.data]);

  const changes = taskChanges(saved, rows);
  const errors = taskErrors(rows);
  const percent = wpPercent(rows);
  useEffect(() => onPercent(rows.length ? percent : null, bacHours), [percent, bacHours, rows.length]);
  useEffect(() => onDirty(changes.length > 0), [changes.length]);

  if (q.error) return <Alert tone="error" title="Nie udało się wczytać zadań WP" action={<Button onClick={q.reload}>Ponów</Button>}>{q.error.message}</Alert>;
  if (rows.length === 0) return null;

  const set = (taskId: number, next: (r: TaskRow) => TaskRow) => setRows((list) => list.map((r) => (r.taskId === taskId ? next(r) : r)));
  const save = async () => {
    setBusy(true);
    try {
      const r = await bridge().call('Cam.SaveTasks', { cam, project, wp, tasks: changes });
      setMessage({ ok: r.ok, text: r.message });
      if (r.ok && r.view) {
        setSaved(r.view.tasks);
        setRows(toTaskRows(r.view.tasks));
      }
    } catch (e) {
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) });
    } finally {
      setBusy(false);
    }
  };
  const today = todayIso();
  const byId = new Map(saved.map((t) => [t.taskId, t]));

  return (
    <section className="cam-step">
      <h3>Zadania WP – postęp</h3>
      <p className="muted">
        Odhacz zadania zrealizowane albo wpisz % częściowy – zaawansowanie liczy się z wag zadań.
        {percent !== null && <> Zaawansowanie WP z zadań: <strong>{formatPl(percent, 0)}%</strong>.</>}
      </p>
      {groups(rows).map((g) => (
        <div className="cam-scroll" key={g.parentId}>
          <table className="cam-years cam-tasks">
            <caption>{g.onWp ? 'Wiersz WP' : g.parent}{g.percent !== null && ` – ${formatPl(g.percent, 0)}%`}</caption>
            <thead>
              <tr>
                <th>Zrealizowane</th>
                <th>Zadanie</th>
                <th className="num">Waga</th>
                <th className="num">% Complete</th>
                <th>Baseline</th>
                <th>Actual Start</th>
                <th>Actual Finish</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {g.rows.map((r) => (
                <tr key={r.taskId}>
                  <td>
                    <input type="checkbox" aria-label={`Zrealizowane: ${r.name}`} checked={r.percentComplete >= 100} disabled={busy}
                      onChange={(e) => set(r.taskId, (x) => toggleDone(x, e.target.checked, byId.get(r.taskId), today))} />
                  </td>
                  <td>{r.name}</td>
                  <td className="num mono">{formatPl(r.weight, 0)}</td>
                  <td className="num">
                    <input className={`ui-input mono${r.error ? ' is-invalid' : ''}`} value={r.text} disabled={busy} aria-label={`% Complete: ${r.name}`}
                      onChange={(e) => set(r.taskId, (x) => editPercent(x, e.target.value, today))} />
                  </td>
                  <td className="muted">{r.baselineStart || r.baselineFinish ? `${r.baselineStart ?? '…'} – ${r.baselineFinish ?? '…'}` : '—'}</td>
                  <td><input className="ui-input" type="date" value={r.actualStart ?? ''} disabled={busy} aria-label={`Actual Start: ${r.name}`}
                    onChange={(e) => set(r.taskId, (x) => editDate(x, 'actualStart', e.target.value))} /></td>
                  <td><input className="ui-input" type="date" value={r.actualFinish ?? ''} disabled={busy} aria-label={`Actual Finish: ${r.name}`}
                    onChange={(e) => set(r.taskId, (x) => editDate(x, 'actualFinish', e.target.value))} /></td>
                  <td className="cam-tone-crit">{r.error}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ))}
      {errors.length > 0 && <p className="cam-tone-crit">{errors.join('; ')}</p>}
      {message && <Alert tone={message.ok ? 'ok' : 'error'}>{message.text}</Alert>}
      <div className="cam-head">
        <p className="muted cam-small">Zapis postępu nie zmienia estymacji ani jej statusu. Nazwy i wagi zadań zmienia się w Strukturze programu.</p>
        <span className="ui-grow" />
        <Button busy={busy} disabled={busy || changes.length === 0 || errors.length > 0} onClick={() => void save()}>
          Zapisz postęp zadań{changes.length > 0 ? ` (${changes.length})` : ''}
        </Button>
      </div>
    </section>
  );
}
