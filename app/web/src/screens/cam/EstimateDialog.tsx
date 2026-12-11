import { useEffect, useMemo, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { CamCalc, CamDraft, CamEditor, CamKind } from '../../bridge/contracts/cam';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, LoadingIndicator, Modal, StatusBadge, useNotify } from '../../ui/components';
import { Tiles } from './CamScreen';
import { addYears, decimalsOf, diffText, edit, formatPl, toLines, toRows, type YearRow } from './form';
import { remainingHours } from './tasks';
import { TasksSection } from './TasksSection';

type Form = {
  forecastStart: string; forecastFinish: string; actualStart: string; actualFinish: string; justification: string;
  hours: YearRow[]; materials: YearRow[]; overheads: YearRow[]; others: YearRow[];
};

const fromEditor = (e: CamEditor): Form => ({
  forecastStart: e.forecastStart ?? '', forecastFinish: e.forecastFinish ?? '', actualStart: e.actualStart ?? '', actualFinish: e.actualFinish ?? '',
  justification: e.justification, hours: toRows(e.hours, decimalsOf('hours')), materials: toRows(e.materials, decimalsOf('materials')),
  overheads: toRows(e.overheads ?? [], decimalsOf('overheads')), others: toRows(e.others, decimalsOf('others')),
});

const toDraft = (f: Form): CamDraft => ({
  forecastStart: f.forecastStart || null, forecastFinish: f.forecastFinish || null, actualStart: f.actualStart || null, actualFinish: f.actualFinish || null,
  justification: f.justification.trim() || null, hours: toLines(f.hours), materials: toLines(f.materials), others: toLines(f.others),
  overheads: toLines(f.overheads),
  invalidValues: [...f.hours, ...f.materials, ...f.overheads, ...f.others].some((r) => r.error !== null),
});

const KIND_TITLES: Record<CamKind, string> = {
  hours: 'Godziny do wykonania (ETC) w latach',
  materials: 'Koszty materiałowe do poniesienia w latach',
  overheads: 'Narzut materiałowy do poniesienia w latach',
  others: 'Inne koszty do poniesienia w latach',
};

/**
 * Formularz estymacji WP w oknie (dotąd formularz ekranu WPF): harmonogram (daty rzeczywiste i prognozy – CAM główny WP), godziny, materiały,
 * narzut materiałowy i inne koszty w latach (rodzaje kosztu części CAM-a – estymacja dzielona), uzasadnienie i wysyłka do Finansów z podsumowaniem; kontekst WP
 * i historia. Wysłana albo zatwierdzona – tylko podgląd.
 */
export function EstimateDialog({ cam, project, wp, onClose }: { cam: string; project: string; wp: string; onClose: (changed: boolean) => void }) {
  const q = useBridgeQuery('Cam.Open', { cam, project, wp });
  const editor = q.data;
  return editor ? (
    <Form key={`${editor.project}/${editor.wp}`} cam={cam} initial={editor} onClose={onClose} />
  ) : (
    <Modal open wide title={`Estymacja WP ${wp} (${project})`} onClose={() => onClose(false)}>
      {q.loading && <LoadingIndicator label="Historia estymacji…" />}
      {q.error && <Alert tone="error" title="Nie udało się otworzyć estymacji" action={<Button onClick={q.reload}>Ponów</Button>}>{q.error.message}</Alert>}
    </Modal>
  );
}

function Form({ cam, initial, onClose }: { cam: string; initial: CamEditor; onClose: (changed: boolean) => void }) {
  const { notifyError } = useNotify();
  const [editor, setEditor] = useState(initial);
  const [base, setBase] = useState(() => fromEditor(initial));
  const [form, setForm] = useState(base);
  const [calc, setCalc] = useState<CamCalc>(initial.calc);
  const [busy, setBusy] = useState<'draft' | 'submit' | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const [saved, setSaved] = useState(false);
  const [confirmClose, setConfirmClose] = useState(false);
  // Zadania WP (sekcja „Zadania WP – postęp”): zaawansowanie z zadań do podpowiedzi godzin, niezapisany postęp – pytanie przy zamknięciu.
  const [tasks, setTasks] = useState<{ percent: number | null; bacHours: number }>({ percent: null, bacHours: 0 });
  const [tasksDirty, setTasksDirty] = useState(false);
  const draft = useMemo(() => toDraft(form), [form]);
  const dirty = JSON.stringify(form) !== JSON.stringify(base);
  const locked = !editor.editable;
  const key = { cam, project: editor.project, wp: editor.wp };

  useEffect(() => {
    if (!dirty) return;
    let live = true;
    const timer = setTimeout(() => {
      bridge().call('Cam.Calculate', { ...key, draft }).then((c) => live && setCalc(c), () => undefined);
    }, 250);
    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [draft]);

  const set = (patch: Partial<Form>) => setForm((f) => ({ ...f, ...patch }));
  const setFinish = (value: string) =>
    setForm((f) => {
      const year = /^\d{4}/.test(value) ? Number(value.slice(0, 4)) : null;
      const grow = (kind: CamKind, rows: YearRow[]) => (year !== null && editor.kinds.includes(kind) ? addYears(rows, year, decimalsOf(kind)) : rows);
      return { ...f, forecastFinish: value, hours: grow('hours', f.hours), materials: grow('materials', f.materials), overheads: grow('overheads', f.overheads),
        others: grow('others', f.others) };
    });

  const save = async (submit: boolean) => {
    setBusy(submit ? 'submit' : 'draft');
    try {
      const r = await bridge().call('Cam.Save', { ...key, draft, submit });
      setMessage({ ok: r.ok, text: r.message });
      if (r.ok && r.editor) {
        setSaved(true);
        setEditor(r.editor);
        setCalc(r.editor.calc);
        const next = fromEditor(r.editor);
        setBase(next);
        setForm(next);
      }
    } catch (e) {
      notifyError('Zapis nieudany', e);
    } finally {
      setBusy(null);
    }
  };
  const close = () => ((dirty && !locked) || tasksDirty ? setConfirmClose(true) : onClose(saved));
  const byTasks = remainingHours(tasks.bacHours, tasks.percent);

  return (
    <Modal open wide title={editor.title} onClose={close}
      footer={
        <>
          <Button variant="ghost" onClick={close}>Zamknij</Button>
          <Button busy={busy === 'draft'} disabled={locked || busy !== null} onClick={() => void save(false)}>Zapisz szkic</Button>
          <Button variant="primary" busy={busy === 'submit'} disabled={locked || busy !== null} onClick={() => void save(true)}>Wyślij do Finansów</Button>
        </>
      }>
      <div className="cam-form">
        <div className="cam-head">
          <p className="muted">{editor.subtitle}</p>
          <span className="ui-grow" />
          <StatusBadge tone={editor.editable ? 'warning' : 'info'} label={editor.status} />
        </div>
        {editor.reviewNote && <Alert tone="error" title="Uwaga analityka">{editor.reviewNote}</Alert>}
        {locked && <p className="muted">Estymacja jest {editor.status.toLowerCase()} – edycja zablokowana do decyzji analityka.</p>}
        <Tiles tiles={editor.context} label="Kontekst WP" />

        {editor.part && (
          <Alert tone="info" title={`Twoja część estymacji: ${editor.part}`}>
            WP estymuje kilku CAM-ów według rodzaju kosztu – uzupełniasz tylko swoją część{editor.main ? ' i daty WP (jesteś CAM-em głównym)' : '; daty WP podaje CAM główny'}.
          </Alert>
        )}

        <TasksSection cam={cam} project={editor.project} wp={editor.wp} onDirty={setTasksDirty}
          onPercent={(percent, bacHours) => setTasks({ percent, bacHours })} />

        {editor.main && (
        <section className="cam-step">
          <h3>1. Harmonogram</h3>
          <div className="cam-dates">
            <span className="muted">Rzeczywiste</span>
            <DateField label="Start" value={form.actualStart} disabled={locked} onChange={(v) => set({ actualStart: v })} />
            <DateField label="Koniec" value={form.actualFinish} disabled={locked} onChange={(v) => set({ actualFinish: v })} />
            <span className="muted">Prognoza (Forecast)</span>
            <DateField label="Start" value={form.forecastStart} disabled={locked} onChange={(v) => set({ forecastStart: v })} />
            <DateField label="Koniec" value={form.forecastFinish} disabled={locked} onChange={setFinish} />
          </div>
          <p className="muted cam-small">{editor.actualNote}</p>
          <p className={calc.finishShifted ? 'cam-tone-warn' : 'muted'}>{calc.finishNote}</p>
          <p className="muted cam-small">Propozycja prognozy: ostatnio wpisana, bez niej najwcześniejsza i najpóźniejsza DATA_PLAN zleceń AHD. Baseline zmienia tylko analityk (Harmonogram i budżet).</p>
        </section>
        )}

        {editor.kinds.map((kind, i) => (
          <section className="cam-step" key={kind}>
            <h3>{i + (editor.main ? 2 : 1)}. {KIND_TITLES[kind]}</h3>
            <p className="muted">{kind === 'hours' ? editor.hoursSource : kind === 'materials' ? editor.materialSource : kind === 'overheads' ? editor.overheadSource : editor.otherSource}</p>
            {kind === 'hours' && byTasks !== null && tasks.percent !== null && (
              <p className="muted cam-small">
                Według zadań WP: zaawansowanie {formatPl(tasks.percent, 0)}% – z BAC {formatPl(tasks.bacHours, 0)} h zostaje ok. {formatPl(byTasks, 0)} h (podpowiedź, nie zmienia propozycji).
              </p>
            )}
            <Years kind={kind} rows={form[kind]} costs={kind === 'hours' ? calc.hourCosts : []} disabled={locked} onChange={(rows) => set({ [kind]: rows })} />
          </section>
        ))}

        <section className="cam-step">
          <h3>{editor.kinds.length + (editor.main ? 2 : 1)}. Uzasadnienie i wysyłka do Finansów</h3>
          <label className="cam-field">
            <span>{calc.justificationLabel}</span>
            <textarea className="ui-input" rows={3} value={form.justification} disabled={locked} onChange={(e) => set({ justification: e.target.value })} />
          </label>
          <Tiles tiles={calc.summary} label="Co trafi do Finansów" />
          {calc.errors && <p className="cam-tone-crit">{calc.errors}</p>}
          {message && <Alert tone={message.ok ? 'ok' : 'error'}>{message.text}</Alert>}
        </section>

        <section className="cam-step">
          <h3>Historia estymacji WP</h3>
          {editor.history.length === 0 ? <p className="muted">Brak – estymacja jeszcze nie zapisana.</p> : (
            <ul className="cam-history">
              {editor.history.map((h, i) => <li key={i}>{h}</li>)}
            </ul>
          )}
        </section>
      </div>
      {confirmClose && (
        <Modal open title="Zamknąć bez zapisu?" onClose={() => setConfirmClose(false)}
          footer={
            <>
              <Button variant="ghost" onClick={() => setConfirmClose(false)}>Wróć do formularza</Button>
              <Button variant="danger" onClick={() => onClose(saved)}>Odrzuć zmiany</Button>
            </>
          }>
          <p>Masz niezapisane zmiany {tasksDirty && !(dirty && !locked) ? 'postępu zadań' : 'estymacji'} WP {editor.wp} – {tasksDirty && !(dirty && !locked) ? 'użyj „Zapisz postęp zadań”' : 'zapisz szkic'}, aby ich nie stracić.</p>
        </Modal>
      )}
    </Modal>
  );
}

function DateField({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <label className="cam-date">
      <span className="muted">{label}</span>
      <input className="ui-input" type="date" value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)} />
    </label>
  );
}

/** Wiersze lat: rok, propozycja, wartość CAM (edycja), różnica; godziny – stawka MPK i koszt. */
function Years({ kind, rows, costs, disabled, onChange }: {
  kind: CamKind;
  rows: YearRow[];
  costs: CamCalc['hourCosts'];
  disabled: boolean;
  onChange: (rows: YearRow[]) => void;
}) {
  const decimals = decimalsOf(kind);
  const hours = kind === 'hours';
  if (rows.length === 0) return <p className="muted">Brak lat do estymacji – ustaw prognozowany koniec.</p>;
  return (
    <div className="cam-scroll">
      <table className="cam-years">
        <thead>
          <tr>
            <th>Rok</th>
            <th className="num">{hours ? 'Propozycja [h]' : 'Propozycja'}</th>
            <th className="num">{hours ? 'CAM [h]' : 'CAM'}</th>
            <th className="num">Różnica</th>
            {hours && <th>Stawka MPK</th>}
            {hours && <th className="num">Koszt</th>}
            <th />
          </tr>
        </thead>
        <tbody>
          {rows.map((r, i) => {
            const cost = costs.find((c) => c.year === r.year);
            return (
              <tr key={r.year}>
                <th scope="row">{r.year}</th>
                <td className="num mono">{r.proposal === null ? '—' : formatPl(r.proposal, decimals)}</td>
                <td className="num">
                  <input className={`ui-input mono${r.error ? ' is-invalid' : ''}`} value={r.text} disabled={disabled} aria-label={`${hours ? 'Godziny' : kind === 'materials' ? 'Materiały' : 'Inne koszty'} ${r.year}`}
                    title="Wartość CAM – liczba (np. 1 250 albo 1250,5)" onChange={(e) => onChange(rows.map((x, j) => (j === i ? edit(x, e.target.value) : x)))} />
                </td>
                <td className="num mono">{diffText(r, decimals)}</td>
                {hours && <td className={cost?.fallback ? 'cam-tone-warn' : 'muted'}>{cost?.rate ?? ''}</td>}
                {hours && <td className="num mono">{cost?.cost ?? ''}</td>}
                <td className="cam-tone-crit">{r.error}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
