import { useEffect, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { RunComparison, RunProblem, RunScreen, RunStep } from '../../../bridge/contracts/runs';
import type { LookupOption } from '../../../bridge/contracts/structure';
import { useBridgeEvent, useBridgeQuery } from '../../../bridge/hooks';
import { Alert, Button, LoadingIndicator, useNotify } from '../../../ui/components';
import { formatDateTime, formatNumber } from '../../../ui/format';
import { Icon } from '../../../ui/icons';
import { plural } from '../../dashboard/dashboard';
import { navigate } from '../../../router/router';
import { setAcwpEntry } from '../acwp/acwp';
import { ACTION_TEXT, brief, compareLine, confirmLabel, groupProblems, stepState, type Brief } from './runBrief';
import { CamReview } from './CamReview';
import { RunDetails } from './RunDetails';
import { ProgramParamsDialog } from './ProgramParamsDialog';
import './run.css';

const POLL_MS = 4000;
const START_ETC = 'Uruchomienie ETC';
const VERIFY = 'Weryfikacja programu';

/**
 * Zakładka Przebieg ekranu programu (docs/pipeline-fazy.md, rozdz. 4.2): asystent mówi prostymi słowami, jak idzie przebieg, co znalazł
 * i czego potrzebuje; decyzja (sprawdź ponownie / akceptuj z komentarzem) w jednym miejscu; etapy na osi; problemy pogrupowane.
 * Porównanie z wcześniejszym uruchomieniem (także zamknięciem okresu); szczegóły (wyniki reguł wiersz po wierszu, linie ACTUALS, macierz
 * kontroli, dziennik, opis, „Otwórz zamknięcie”) – sekcja RunDetails; estymacje CAM – w decyzji etapu „Zatwierdzenie ETC”.
 */
export function RunTab({ code }: { code: string }) {
  const [pinId, setPinIdState] = useState<number | null>(null);
  // null – poprzednie zakończone uruchomienie, 0 – bez porównania.
  const [comparePinId, setComparePinId] = useState<number | null>(null);
  const setPinId = (id: number | null) => {
    setPinIdState(id);
    setComparePinId(null);
  };
  const query = useBridgeQuery('Projects.GetRun', { code, pinId, comparePinId });
  const [view, setView] = useState<RunScreen | null>(null);
  const [progress, setProgress] = useState<string | null>(null);
  useEffect(() => {
    if (query.data) {
      setView(query.data);
      setProgress(query.data.progress);
    }
  }, [query.data]);
  useBridgeEvent('Projects.RunProgress', (e) => {
    if (e.code !== code) return;
    setProgress(e.text);
    query.reload();
  });
  useBridgeEvent('Projects.RunFinished', (e) => e.code === code && query.reload());
  // Przebieg trwa (także na innym komputerze) – odświeżanie co kilka sekund.
  useEffect(() => {
    if (!view?.running) return;
    const t = setInterval(query.reload, POLL_MS);
    return () => clearInterval(t);
  }, [view?.running, query.reload]);

  if (!view && query.loading) return <LoadingIndicator label="Wczytywanie przebiegu…" />;
  if (!view && query.error)
    return (
      <Alert tone="error" title="Nie udało się wczytać przebiegu" action={<Button onClick={query.reload}>Ponów</Button>}>
        {query.error.message}
      </Alert>
    );
  if (!view) return null;

  const b = brief({ ...view, progress: progress ?? view.progress });
  return (
    <div className="run ui-stack">
      <Assistant view={view} brief={b} onPin={setPinId} onReload={query.reload} />
      {b.next.kind === 'decide' && view.pin && <Decision code={code} pinId={view.pin.pinId} step={b.next.step} currencySets={view.currencySets ?? []} onDone={query.reload} />}
      {view.pin && (
        <div className="run-grid">
          <Steps steps={view.steps} />
          <Findings view={view} />
        </div>
      )}
      {view.pin && (view.compareOptions?.length ?? 0) > 0 && <Comparison view={view} value={comparePinId} onChange={setComparePinId} />}
      <RunDetails view={view} onReload={query.reload} />
    </div>
  );
}

/** Panel asystenta: pierścień postępu, nagłówek, wyjaśnienie, główna akcja, wybór uruchomienia. */
function Assistant({ view, brief: b, onPin, onReload }: { view: RunScreen; brief: Brief; onPin: (id: number | null) => void; onReload: () => void }) {
  const { notify, notifyError } = useNotify();
  const [busy, setBusy] = useState(false);
  const act = async (call: () => Promise<{ started: boolean; message: string }>) => {
    setBusy(true);
    try {
      const r = await call();
      notify({ tone: r.started ? 'info' : 'warning', title: r.started ? 'Przebieg ruszył' : 'Przebieg nie ruszył', message: r.message });
      onPin(null);
      onReload();
    } catch (error) {
      notifyError('Nie udało się', error);
    } finally {
      setBusy(false);
    }
  };
  const pin = view.pin;
  return (
    <section className={`jarvis tone-${b.tone}`} aria-live="polite">
      <Ring done={b.done} total={b.total} tone={b.tone} />
      <div className="jarvis__body">
        <div className="jarvis__meta">
          <span className="jarvis__dot" />
          <span>Asystent przebiegu</span>
          {pin && (
            <span>
              · {pin.code} #{pin.pinNo}
              {pin.period && ` · okres ${pin.period}`}
              {pin.isClosingWeek && ' · tydzień zamykający'} · start {formatDateTime(pin.startedAt)} ({pin.startedBy})
            </span>
          )}
        </div>
        <h2 className="jarvis__headline">{b.headline}</h2>
        {[...b.details, ...(b.tone !== 'working' ? [compareLine(view)] : [])].filter((d): d is string => !!d).map((d) => (
          <p key={d} className="jarvis__line">{d}</p>
        ))}
        <div className="jarvis__actions">
          {b.next.kind === 'start' && (
            <Button variant="primary" icon="play" busy={busy} onClick={() => void act(() => bridge().call('Projects.StartRun', { code: view.code }))}>
              Uruchom przebieg
            </Button>
          )}
          {b.next.kind === 'continue' && pin && (
            <Button variant="primary" icon="play" busy={busy} onClick={() => void act(() => bridge().call('Projects.ContinueRun', { code: view.code, pinId: pin.pinId }))}>
              Kontynuuj przebieg
            </Button>
          )}
          {b.next.kind === 'decide' && (
            <Button variant="primary" icon="down" onClick={() => document.getElementById('run-decision')?.scrollIntoView({ behavior: 'smooth', block: 'start' })}>
              Przejdź do decyzji
            </Button>
          )}
          {b.next.kind !== 'start' && view.canStart && pin?.isLatest && !pin.isFrozen && (
            <Button variant="ghost" icon="play" busy={busy} onClick={() => void act(() => bridge().call('Projects.StartRun', { code: view.code }))}
              title="Nowe uruchomienie: od początku, na najnowszych danych">
              Nowe uruchomienie
            </Button>
          )}
          {pin && (
            <Button variant="ghost" icon="history" title="Co zmieniło się w ACWP względem poprzedniego okresu – od ogółu do linii ACTUALS"
              onClick={() => {
                setAcwpEntry(view.code, { pinId: pin.isLatest ? null : pin.pinId, from: 'run' });
                navigate(`/projects/${encodeURIComponent(view.code)}/acwp`);
              }}>
              Zmiany ACWP
            </Button>
          )}
          <span className="ui-grow" />
          {view.pins.length > 1 && (
            <label className="jarvis__pins">
              <span>Uruchomienie</span>
              <select value={pin?.pinId ?? ''} onChange={(e) => onPin(Number(e.target.value) === view.pins[0]?.pinId ? null : Number(e.target.value))}>
                {view.pins.map((p) => (
                  <option key={p.pinId} value={p.pinId}>
                    {p.code} #{p.pinNo}
                    {p.isLatest ? ' (najnowsze)' : ''} – {p.status} · {formatDateTime(p.startedAt)}
                  </option>
                ))}
              </select>
            </label>
          )}
        </div>
      </div>
    </section>
  );
}

function Ring({ done, total, tone }: { done: number; total: number; tone: string }) {
  const r = 46;
  const c = 2 * Math.PI * r;
  const part = total > 0 ? done / total : 0;
  return (
    <div className={`jarvis__ring tone-${tone}`} role="img" aria-label={`Zrobione ${done} z ${total} etapów`}>
      <svg viewBox="0 0 120 120" aria-hidden="true">
        <circle className="jarvis__ring-track" cx="60" cy="60" r={r} />
        <circle className="jarvis__ring-value" cx="60" cy="60" r={r} strokeDasharray={`${c * part} ${c}`} transform="rotate(-90 60 60)" />
        <circle className="jarvis__ring-orbit" cx="60" cy="60" r="56" />
      </svg>
      <div className="jarvis__ring-text">
        <strong>{total > 0 ? `${done}/${total}` : '–'}</strong>
        <span>etapów</span>
      </div>
    </div>
  );
}

/** Decyzja na etapie: sprawdź ponownie (po poprawie danych) albo akceptacja z komentarzem. */
function Decision({ code, pinId, step, currencySets, onDone }: { code: string; pinId: number; step: RunStep; currencySets: LookupOption[]; onDone: () => void }) {
  const { notify, notifyError } = useNotify();
  const [comment, setComment] = useState('');
  const [params, setParams] = useState(false);
  const [busy, setBusy] = useState<'confirm' | 'rerun' | null>(null);
  const failed = step.status === 'Błąd';
  const run = async (kind: 'confirm' | 'rerun') => {
    setBusy(kind);
    try {
      const r = kind === 'confirm'
        ? await bridge().call('Projects.ConfirmStep', { code, pinId, stepNo: step.no, comment: comment.trim() })
        : await bridge().call('Projects.RerunStep', { code, pinId, stepNo: step.no });
      notify({ tone: r.started ? 'ok' : 'warning', title: r.started ? 'Przyjąłem' : 'Nie ruszyło', message: r.message });
      setComment('');
      onDone();
    } catch (error) {
      notifyError('Nie udało się', error);
    } finally {
      setBusy(null);
    }
  };
  return (
    <section id="run-decision" className={`ui-card run-decision${failed ? ' is-error' : ''}`}>
      <header>
        <h2>Twoja decyzja – etap {step.no} „{step.name}”</h2>
        <p className="muted">{failed ? 'Przebieg stoi, dopóki nie wybierzesz jednej z dróg.' : 'Przebieg czeka na Twoje potwierdzenie.'}</p>
      </header>
      {(step.action === 'Zatwierdzenie ETC' || step.action === START_ETC) && <CamReview code={code} pinId={pinId} stepNo={step.no} stage={step.action === START_ETC ? 'start' : 'approve'} />}
      <div className="run-decision__options">
        {step.canRerun && failed && step.action === VERIFY && (
          <div className="run-option">
            <h3>
              <Icon name="settings" /> Uzupełnij parametry
            </h3>
            <p>Wybierz źródła danych i zestaw walutowy ACTUALS – zapiszę je w słownikach programu i sprawdzę etap jeszcze raz.</p>
            <Button variant="primary" icon="settings" disabled={busy !== null} onClick={() => setParams(true)}>
              Uzupełnij parametry…
            </Button>
            <ProgramParamsDialog code={code} currencySets={currencySets} open={params} onClose={() => setParams(false)}
              onSaved={() => {
                setParams(false);
                void run('rerun');
              }} />
          </div>
        )}
        {step.canRerun && (failed || step.action === START_ETC) && (
          <div className="run-option">
            <h3>
              <Icon name="refresh" /> {failed ? 'Poprawiłem dane' : 'CAM-owie wysłali estymacje'}
            </h3>
            <p>
              {failed
                ? 'Popraw przyczynę (np. zaznacz WP w strukturze, uzupełnij słownik albo kurs) i sprawdź etap jeszcze raz. Późniejsze etapy wykonam od nowa.'
                : 'Sprawdzę estymacje jeszcze raz – gdy wszystkie wymagane WP są wysłane, przebieg pójdzie dalej (CAM-owie już powiadomieni nie dostaną drugiego e-maila).'}
            </p>
            <Button icon="refresh" busy={busy === 'rerun'} disabled={busy !== null} onClick={() => void run('rerun')}>
              Sprawdź ponownie
            </Button>
          </div>
        )}
        {step.canConfirm && (
          <div className="run-option">
            <h3>
              <Icon name="check" /> {failed ? 'Akceptuję błędy' : 'Akceptuję'}
            </h3>
            <p>
              {failed
                ? 'Gdy błąd jest znany i nie psuje wyniku. Błędy zostaną zapisane przy etapie razem z Twoim komentarzem.'
                : step.warnings > 0
                  ? `Przejrzyj ostrzeżenia (${step.warnings}) niżej. Twój komentarz zostanie zapisany przy etapie.`
                  : 'Twój komentarz zostanie zapisany przy etapie (kto, kiedy, dlaczego).'}
              {step.action === 'Zatwierdzenie ETC' && ' Estymacje poszczególnych WP (zatwierdź / zwróć CAM-owi) – powyżej.'}
              {step.action === START_ETC && ' Brakujące estymacje – lista powyżej; Finanse zobaczą je w „Zatwierdzenie ETC”.'}
            </p>
            <label className="run-comment">
              <span>Komentarz (wymagany) – dlaczego akceptujesz?</span>
              <textarea value={comment} onChange={(e) => setComment(e.target.value)} rows={2} placeholder="np. Znany przypadek – uzgodnione z Finansami, poprawa w następnym tygodniu" />
            </label>
            <Button variant={failed ? 'danger' : 'primary'} icon="check" busy={busy === 'confirm'} disabled={busy !== null || !comment.trim()} onClick={() => void run('confirm')}>
              {confirmLabel(step)}
            </Button>
          </div>
        )}
      </div>
    </section>
  );
}

const STEP_ICON: Record<string, 'check' | 'x' | 'alert' | 'play' | 'refresh'> = { ok: 'check', error: 'x', attention: 'alert', working: 'play', idle: 'refresh' };

function Steps({ steps }: { steps: RunStep[] }) {
  return (
    <section className="ui-card run-steps">
      <h2>Etapy</h2>
      <ol>
        {steps.map((s) => {
          const st = stepState(s);
          return (
            <li key={s.no} className={`run-step tone-${st.tone}${s.status === 'Oczekuje' ? ' is-waiting' : ''}`}>
              <span className="run-step__dot">{s.status === 'Oczekuje' ? s.no : <Icon name={STEP_ICON[st.tone] ?? 'check'} />}</span>
              <div>
                <div className="run-step__head">
                  <strong>{s.name}</strong> <span className="run-step__state">{st.label}</span>
                </div>
                <div className="muted run-step__what">{ACTION_TEXT[s.action] ?? s.action}</div>
                {s.finishedAt && s.status !== 'W toku' && (
                  <div className="muted run-step__when">
                    {formatDateTime(s.finishedAt)}
                    {s.actedBy && ` · ${s.actedBy}`}
                  </div>
                )}
                {s.comment && <blockquote className="run-step__comment">{s.comment}</blockquote>}
              </div>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

const SHOW = 5;

function Findings({ view }: { view: RunScreen }) {
  const groups = groupProblems(view.problems);
  const [open, setOpen] = useState<Record<string, boolean>>({});
  // Błędy etapu, którego nikt już nie blokuje (zaakceptowane z komentarzem) – nie są „blokujące”.
  const accepted = new Set(view.steps.filter((s) => s.errors > 0 && s.status !== 'Błąd').map((s) => s.no));
  const isAccepted = (stepNo: number | null) => stepNo != null && accepted.has(stepNo);
  const errors = view.problems.filter((p) => p.level === 'error').length;
  const warnings = view.problems.length - errors;
  return (
    <section className="ui-card run-findings">
      <h2>Co znalazłem</h2>
      {groups.length === 0 ? (
        <p className="run-findings__clean">
          <Icon name="check" /> Nic niepokojącego – kontrole przeszły bez błędów i ostrzeżeń.
        </p>
      ) : (
        <p className="muted">
          {[errors > 0 && plural(errors, 'błąd', 'błędy', 'błędów'), warnings > 0 && plural(warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')].filter(Boolean).join(' i ')}
          {view.problemTotal > view.problems.length && ` (pokazane ${view.problems.length} – do 100 na kontrolę; wszystkie – „Szczegóły przebiegu” niżej)`}. Błąd blokuje przebieg (chyba że go zaakceptowano), ostrzeżenie – tylko informuje.
        </p>
      )}
      {groups.map((g) => {
        const key = `${g.level}|${g.check}`;
        const all = open[key];
        const items = all ? g.items : g.items.slice(0, SHOW);
        return (
          <div key={key} className={`run-problem is-${g.level}${g.level === 'error' && isAccepted(g.stepNo) ? ' is-accepted' : ''}`}>
            <div className="run-problem__head">
              <span className="run-problem__badge">{g.level === 'warning' ? 'Ostrzeżenie' : isAccepted(g.stepNo) ? 'Błąd – zaakceptowany' : 'Błąd – blokuje'}</span>
              <strong>{g.check}</strong>
              <span className="muted">
                {plural(g.items.length, 'pozycja', 'pozycje', 'pozycji')}
                {g.stepNo != null && ` · etap ${g.stepNo}`}
              </span>
            </div>
            <ul>
              {items.map((p, i) => (
                <li key={i}>
                  {p.element && <span className="mono run-problem__el">{p.element}</span>}
                  <span>
                    {p.message} <ChangeTag p={p} />
                  </span>
                  {p.amount != null && <span className="mono run-problem__amount">{formatNumber(p.amount)}</span>}
                </li>
              ))}
            </ul>
            {g.items.length > SHOW && (
              <button type="button" className="run-link" onClick={() => setOpen({ ...open, [key]: !all })}>
                {all ? 'Pokaż mniej' : `Pokaż wszystkie (${g.items.length})`}
              </button>
            )}
          </div>
        );
      })}
    </section>
  );
}

function ChangeTag({ p }: { p: RunProblem }) {
  if (p.change === 'new') return <span className="run-tag is-new">nowy</span>;
  if (p.change === 'changed') return <span className="run-tag is-changed" title="Kwota w uruchomieniu porównywanym">było {formatNumber(p.before ?? null)}</span>;
  if (p.change === 'same') return <span className="run-tag">nadal</span>;
  return null;
}

/** „<b>6</b> nowych” – liczba wyróżniona, słowo w odpowiedniej formie. */
const chip = (n: number, one: string, few: string, many: string) => {
  const word = plural(n, one, few, many).slice(String(n).length);
  return (
    <>
      <strong>{n}</strong>
      {word}
    </>
  );
};

const pinLabel = (p: { code: string; pinNo: number; period: string | null; isPeriodClose?: boolean; status: string; startedAt: string }) =>
  `${p.code} #${p.pinNo}${p.isPeriodClose ? ` – zamknięcie okresu ${p.period}` : ''} – ${p.status} · ${formatDateTime(p.startedAt)}`;

/** Porównanie z wcześniejszym uruchomieniem (także zamknięciem wcześniejszego okresu): kontrole było → jest, rozwiązane problemy. */
function Comparison({ view, value, onChange }: { view: RunScreen; value: number | null; onChange: (id: number | null) => void }) {
  const c: RunComparison | null = view.comparison;
  const [all, setAll] = useState(false);
  const options = view.compareOptions ?? [];
  const delta = (now: number, before: number) =>
    now === before ? <span className="muted">bez zmian</span> : now > before ? <span className="run-up">▲ +{now - before}</span> : <span className="run-down">▼ −{before - now}</span>;
  const money = (v: number | null) => (v == null ? '–' : formatNumber(v));
  return (
    <section className="ui-card run-compare">
      <header className="run-compare__head">
        <h2>Porównanie z wcześniejszym uruchomieniem</h2>
        <span className="ui-grow" />
        <label className="run-compare__pick">
          <span>Porównaj z</span>
          <select value={value === null ? '' : String(value)} onChange={(e) => onChange(e.target.value === '' ? null : Number(e.target.value))}>
            <option value="">poprzednim uruchomieniem</option>
            {options.map((p) => (
              <option key={p.pinId} value={p.pinId}>
                {pinLabel(p)}
              </option>
            ))}
            <option value="0">bez porównania</option>
          </select>
        </label>
      </header>
      {!c ? (
        <p className="muted">Porównanie wyłączone.</p>
      ) : (
        <>
          <p className="muted">
            Było: {pinLabel(c.base)}. Jest: {view.pin && pinLabel(view.pin)}.
          </p>
          <div className="run-compare__chips">
            <span className="run-chip is-new">{chip(c.new, 'nowy', 'nowe', 'nowych')}</span>
            <span className="run-chip"><strong>{c.same + c.changed}</strong> nadal{c.changed > 0 && ` (${c.changed} ze zmienioną kwotą)`}</span>
            <span className="run-chip is-ok">{chip(c.resolvedCount, 'rozwiązany', 'rozwiązane', 'rozwiązanych')}</span>
          </div>
          {c.checks.length > 0 && (
            <table className="run-compare__table">
              <thead>
                <tr>
                  <th>Kontrola</th>
                  <th className="num">Było</th>
                  <th className="num">Jest</th>
                  <th>Zmiana</th>
                  <th className="num">Nowe</th>
                  <th className="num">Rozwiązane</th>
                  <th className="num">Kwota było</th>
                  <th className="num">Kwota jest</th>
                </tr>
              </thead>
              <tbody>
                {c.checks.map((k) => (
                  <tr key={`${k.level}|${k.check}`} className={`is-${k.level}`}>
                    <td>
                      <span className="run-problem__badge">{k.level === 'error' ? 'Błąd' : 'Ostrz.'}</span> {k.check}
                      {k.stepNo != null && <span className="muted"> · etap {k.stepNo}</span>}
                    </td>
                    <td className="num mono">{k.before}</td>
                    <td className="num mono">{k.now}</td>
                    <td>{delta(k.now, k.before)}</td>
                    <td className="num mono">{k.new || '–'}</td>
                    <td className="num mono">{k.resolved || '–'}</td>
                    <td className="num mono">{money(k.amountBefore)}</td>
                    <td className="num mono">{money(k.amountNow)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {c.resolved.length > 0 && (
            <div className="run-compare__resolved">
              <h3>Rozwiązane od tamtej pory</h3>
              <ul>
                {(all ? c.resolved : c.resolved.slice(0, SHOW)).map((p, i) => (
                  <li key={i}>
                    <Icon name="check" /> <strong>{p.check}</strong>
                    {p.element && <span className="mono"> {p.element}</span>} <span className="muted">– {p.message}</span>
                    {p.amount != null && <span className="mono run-problem__amount">{formatNumber(p.amount)}</span>}
                  </li>
                ))}
              </ul>
              {c.resolved.length > SHOW && (
                <button type="button" className="run-link" onClick={() => setAll(!all)}>
                  {all ? 'Pokaż mniej' : `Pokaż wszystkie (${c.resolvedCount})`}
                </button>
              )}
            </div>
          )}
        </>
      )}
    </section>
  );
}
