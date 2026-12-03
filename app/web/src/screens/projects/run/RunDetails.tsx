import { useEffect, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { RunDetails as RunDetailsView, RunChangesLink, RunFixLink, RunIssueItem, RunLines, RunRule } from '../../../bridge/contracts/runDetails';
import type { RunScreen, RunStep } from '../../../bridge/contracts/runs';
import { useBridgeQuery } from '../../../bridge/hooks';
import { navigate } from '../../../router/router';
import { Alert, Button, EmptyState, LoadingIndicator, Modal, StatusBadge, useNotify, type Tone } from '../../../ui/components';
import { formatDateTime, formatNumber } from '../../../ui/format';
import { setAcwpEntry } from '../acwp/acwp';
import { requestDictionaryOpen } from '../../dictionaries/DictionaryWorkspace';
import { CamReview } from './CamReview';

// Szczegóły przebiegu programu (docs/pipeline-fazy.md, rozdz. 4.2) – to, co dotąd pokazywał panel przebiegu WPF: wyniki reguł etapu
// wiersz po wierszu (okno reguły: kontekst, tabela wyniku, linie ACTUALS, Excel), macierz kontroli ostatnich uruchomień, dziennik,
// opis przebiegu, „Otwórz zamknięcie”. Od ogółu do szczegółu: lista reguł → okno reguły → wiersz → linie ACTUALS.

const LEVEL_TONE: Record<string, Tone> = { error: 'error', warning: 'warning', info: 'info', ok: 'ok', ERROR: 'error', WARNING: 'warning', INFO: 'info', OK: 'ok' };

/** „Pokaż zmiany” (ekran Zmiany ACWP w zakresie wyniku) i „Popraw w aplikacji” (słownik z filtrem). */
export function useRunLinks(code: string) {
  const { notifyError } = useNotify();
  const showChanges = (c: RunChangesLink) => {
    setAcwpEntry(code, { kind: c.kind, wbsElements: c.wbsElements, costElement: c.costElement, scope: c.scope, pinId: c.pinId, from: 'run' });
    navigate(`/projects/${encodeURIComponent(code)}/acwp`);
  };
  const fix = async (f: RunFixLink) => {
    try {
      const target = await bridge().call('Projects.FixTarget', { dictionary: f.dictionary });
      if (target.scope === 'global') {
        requestDictionaryOpen(null, target.dictionary, f.filter);
        navigate('/dictionaries');
      } else {
        requestDictionaryOpen(code, target.dictionary, f.filter);
        navigate(`/projects/${encodeURIComponent(code)}/${target.tab ?? 'dictionaries'}`);
      }
    } catch (error) {
      notifyError('Nie można otworzyć słownika', error);
    }
  };
  return { showChanges, fix };
}

function LinkActions({ code, changes, fix }: { code: string; changes: RunChangesLink | null; fix: RunFixLink | null }) {
  const links = useRunLinks(code);
  if (!changes && !fix) return null;
  return (
    <span className="rd-actions">
      {changes && (
        <Button size="sm" variant="ghost" icon="history" title={`Zmiany ACWP: ${changes.scope}`} onClick={() => links.showChanges(changes)}>
          Pokaż zmiany
        </Button>
      )}
      {fix && (
        <Button size="sm" variant="ghost" icon="book" title={`Słownik „${fix.dictionary}”${fix.filter ? `, filtr ${fix.filter}` : ''}`} onClick={() => void links.fix(fix)}>
          Popraw w aplikacji
        </Button>
      )}
    </span>
  );
}

type Tab = 'results' | 'matrix' | 'cam' | 'log' | 'about';
const TABS: Array<[Tab, string]> = [
  ['results', 'Wyniki reguł'],
  ['matrix', 'Macierz kontroli'],
  ['cam', 'Estymacje CAM'],
  ['log', 'Dziennik'],
  ['about', 'Opis przebiegu'],
];

/** Sekcja „Szczegóły przebiegu” pod asystentem: zakładki wyników, macierzy, dziennika i opisu; „Otwórz zamknięcie”. */
export function RunDetails({ view, onReload }: { view: RunScreen; onReload: () => void }) {
  const pin = view.pin;
  const details = useBridgeQuery('Runs.Details', { project: view.code, pinId: pin?.pinId ?? null });
  const [tab, setTab] = useState<Tab>('results');
  const [reopen, setReopen] = useState(false);
  // Odświeżenie przy zmianie stanu przebiegu (etap, decyzja).
  const stamp = `${pin?.pinId}|${pin?.status}|${view.steps.map((s) => s.status).join(',')}`;
  useEffect(() => details.reload(), [stamp]); // eslint-disable-line react-hooks/exhaustive-deps
  const d = details.data;
  // Etap „Zatwierdzenie ETC” wykonany albo czekający – estymacje CAM cyklu (decyzje – w panelu decyzji, gdy etap czeka).
  const etc = view.steps.find((s) => s.action === 'Zatwierdzenie ETC' && s.status !== 'Oczekuje');
  const shown: Tab = tab === 'cam' && !etc ? 'results' : tab;
  return (
    <section className="ui-card rd" aria-label="Szczegóły przebiegu">
      <header className="rd-head">
        <h2>Szczegóły przebiegu</h2>
        <nav className="rd-tabs" role="tablist">
          {TABS.filter(([key]) => key !== 'cam' || etc).map(([key, label]) => (
            <button key={key} type="button" role="tab" aria-selected={shown === key} className={shown === key ? 'is-active' : ''} onClick={() => setTab(key)}>
              {label}
            </button>
          ))}
        </nav>
        <span className="ui-grow" />
        {d?.canReopen && pin && (
          <Button size="sm" icon="refresh" onClick={() => setReopen(true)} title={d.frozenText}>
            Otwórz zamknięcie
          </Button>
        )}
      </header>
      {d?.frozenText && <p className="rd-frozen">{d.frozenText}</p>}
      {details.error && !d && (
        <Alert tone="error" title="Nie udało się wczytać szczegółów" action={<Button onClick={details.reload}>Ponów</Button>}>
          {details.error.message}
        </Alert>
      )}
      {!d && !details.error && <LoadingIndicator label="Wczytywanie szczegółów…" />}
      {d && shown === 'results' && pin && <Results code={view.code} pinId={pin.pinId} steps={view.steps} />}
      {d && shown === 'results' && !pin && <EmptyState icon="inbox" title="Brak uruchomień" />}
      {d && shown === 'matrix' && <Matrix code={view.code} details={d} />}
      {d && shown === 'cam' && etc && pin && <CamReview code={view.code} pinId={pin.pinId} stepNo={etc.no} />}
      {d && shown === 'log' && (
        d.log.length === 0 ? <p className="muted">Brak wpisów dziennika.</p> : (
          <table className="rd-table">
            <thead>
              <tr><th>Kiedy</th><th>Kto</th><th>Zdarzenie</th></tr>
            </thead>
            <tbody>
              {d.log.map((e, i) => (
                <tr key={i}>
                  <td className="mono rd-nowrap">{formatDateTime(e.at)}</td>
                  <td className="rd-nowrap">{e.user}</td>
                  <td>{e.message}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )
      )}
      {d && shown === 'about' && (
        <div className="rd-about">
          <p>{d.assigned}</p>
          {d.definition && <p>{d.definition}</p>}
          {d.scope && <p className="muted">{d.scope}</p>}
          {d.pinChanges && <Alert tone="info" title="Zmiany po przypięciu stanu">{d.pinChanges}</Alert>}
          {d.steps.length > 0 && (
            <table className="rd-table">
              <thead>
                <tr><th>Etap</th><th>Bramka</th><th>Opis</th></tr>
              </thead>
              <tbody>
                {d.steps.map((s) => (
                  <tr key={s.no}>
                    <td>{s.no}. {view.steps.find((x) => x.no === s.no)?.name}</td>
                    <td>{s.gate || '–'}</td>
                    <td>{s.description ?? ''}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
      {reopen && pin && (
        <ReopenDialog code={view.code} pinId={pin.pinId} text={d?.frozenText ?? ''} onClose={() => setReopen(false)} onDone={() => { setReopen(false); onReload(); }} />
      )}
    </section>
  );
}

/** Wyniki etapu: lista reguł od najgorszej; reguła → okno z wynikiem wiersz po wierszu. */
function Results({ code, pinId, steps }: { code: string; pinId: number; steps: RunStep[] }) {
  const checkSteps = steps.filter((s) => s.status !== 'Oczekuje');
  const first = checkSteps.find((s) => s.errors > 0) ?? checkSteps.find((s) => s.warnings > 0) ?? checkSteps.find((s) => s.action === 'Kontrole') ?? checkSteps[0];
  const [stepNo, setStepNo] = useState<number | null>(first?.no ?? null);
  useEffect(() => setStepNo(first?.no ?? null), [pinId]); // eslint-disable-line react-hooks/exhaustive-deps
  const results = useBridgeQuery('Runs.StepResults', { project: code, pinId, stepNo: steps.length > 0 ? stepNo : null });
  const [rule, setRule] = useState<string | null>(null);
  return (
    <div className="rd-results">
      {steps.length > 0 && (
        <label className="rd-pick">
          <span>Etap</span>
          <select value={stepNo ?? ''} onChange={(e) => setStepNo(Number(e.target.value))}>
            {steps.map((s) => (
              <option key={s.no} value={s.no}>
                {s.no}. {s.name} – {s.status}
                {s.errors > 0 ? ` · ${s.errors} ERROR` : ''}
                {s.warnings > 0 ? ` · ${s.warnings} WARNING` : ''}
              </option>
            ))}
          </select>
        </label>
      )}
      {results.loading && !results.data && <LoadingIndicator label="Wczytywanie wyników…" />}
      {results.error && <Alert tone="error" title="Nie udało się wczytać wyników">{results.error.message}</Alert>}
      {results.data && results.data.length === 0 && <p className="muted">Etap bez wyników kontroli.</p>}
      {results.data && results.data.length > 0 && (
        <ul className="rd-rules">
          {results.data.map((r) => (
            <li key={r.name}>
              <button type="button" onClick={() => setRule(r.name)}>
                <StatusBadge tone={LEVEL_TONE[r.level] ?? 'neutral'} label={r.levelText} />
                <strong>{r.name}</strong>
                <span className="muted">{r.problems > 0 ? `${r.problems} ${r.problems === 1 ? 'wiersz' : 'wierszy'}` : 'bez problemów'}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
      {rule && <RuleDialog code={code} pinId={pinId} stepNo={steps.length > 0 ? stepNo : null} rule={rule} onClose={() => setRule(null)} />}
    </div>
  );
}

/** Okno reguły: co sprawdza, na jakich danych, tabela wyniku; wybrany wiersz – wskazówka, akcje, linie ACTUALS; Excel. */
function RuleDialog({ code, pinId, stepNo, rule, onClose }: { code: string; pinId: number; stepNo: number | null; rule: string; onClose: () => void }) {
  const { notify, notifyError } = useNotify();
  const q = useBridgeQuery('Runs.Rule', { project: code, pinId, stepNo, rule });
  const [row, setRow] = useState<number | null>(null);
  const [lines, setLines] = useState<RunLines | null>(null);
  const [busy, setBusy] = useState<'lines' | 'export' | null>(null);
  const r: RunRule | null = q.data ?? null;
  const selected = r && row !== null ? r.rows[row] : null;
  const pick = (i: number) => {
    setRow(i);
    setLines(null);
  };
  const loadLines = async () => {
    if (row === null) return;
    setBusy('lines');
    try {
      setLines(await bridge().call('Runs.Lines', { project: code, pinId, stepNo, rule, row }, { timeoutMs: 120_000 }));
    } catch (error) {
      notifyError('Nie udało się wczytać linii ACTUALS', error);
    } finally {
      setBusy(null);
    }
  };
  const exportExcel = async () => {
    setBusy('export');
    try {
      const res = await bridge().call('Runs.Export', { project: code, pinId, stepNo, rule, row }, { timeoutMs: 300_000 });
      notify({ tone: res.done ? 'ok' : 'info', title: res.done ? 'Zapisano' : 'Nie zapisano', message: res.message });
    } catch (error) {
      notifyError('Nie udało się zapisać do Excela', error);
    } finally {
      setBusy(null);
    }
  };
  return (
    <Modal open wide title={`Wynik reguły – ${rule}`} onClose={onClose}
      footer={
        <Button icon="download" busy={busy === 'export'} disabled={!r} onClick={() => void exportExcel()}
          title={row === null ? 'Wynik reguły do Excela' : 'Wynik reguły i linie ACTUALS zaznaczonego wiersza do Excela'}>
          Do Excela
        </Button>
      }>
      {q.loading && !r && <LoadingIndicator label="Wczytywanie wyniku…" />}
      {q.error && <Alert tone="error" title="Nie udało się wczytać wyniku">{q.error.message}</Alert>}
      {r && (
        <div className="rd-rule">
          <p><strong>Co sprawdza:</strong> {r.context}</p>
          {r.data && <p className="muted">{r.data}</p>}
          <p className="muted">{r.scope}</p>
          {r.commonHint && <Alert tone="info" title="Wskazówka">{r.commonHint}</Alert>}
          <div className="rd-scroll">
            <table className="rd-table is-pickable">
              <thead>
                <tr>
                  <th>Nr</th>
                  <th>Poziom</th>
                  <th>Problem</th>
                  {r.columns.map((c) => (
                    <th key={c} className={r.numeric.includes(c) ? 'num' : ''}>{c}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {r.rows.map((x) => (
                  <tr key={x.index} className={x.index === row ? 'is-selected' : ''} onClick={() => pick(x.index)} aria-selected={x.index === row}>
                    <td className="mono">{x.index + 1}</td>
                    <td><StatusBadge tone={LEVEL_TONE[x.level] ?? 'neutral'} label={x.level} /></td>
                    <td>{x.problem}</td>
                    {x.values.map((v, i) => (
                      <td key={i} className={r.numeric.includes(r.columns[i] ?? '') ? 'num mono' : 'mono'}>{v}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {r.rows.length === 0 && <p className="muted">Reguła bez wierszy wyniku.</p>}
          {selected ? (
            <div className="rd-row">
              <h3>Wiersz {selected.index + 1}: {selected.problem}</h3>
              {selected.hint && !r.commonHint && <p>{selected.hint}</p>}
              <div className="rd-row__actions">
                <LinkActions code={code} changes={selected.changes} fix={selected.fix} />
                <Button size="sm" icon="database" busy={busy === 'lines'} onClick={() => void loadLines()}>
                  Linie ACTUALS
                </Button>
              </div>
              {lines && <LinesTable lines={lines} />}
            </div>
          ) : (
            r.rows.length > 0 && <p className="muted">Zaznacz wiersz, aby zobaczyć wskazówkę, zmiany ACWP, słownik do poprawy i linie ACTUALS.</p>
          )}
        </div>
      )}
    </Modal>
  );
}

function LinesTable({ lines }: { lines: RunLines }) {
  return (
    <div className="rd-lines">
      <p className="muted">{lines.title}</p>
      {lines.lines.length > 0 && (
        <div className="rd-scroll">
          <table className="rd-table">
            <thead>
              <tr>
                <th>Element WBS</th><th>Cost element</th><th>Okres</th><th>Created on</th><th>Opis cost elementu</th><th>Opis</th><th>Partner</th>
                <th>Zamówienie</th><th>Faktura</th><th>Zlecenie</th><th className="num">Ilość</th><th className="num">Kwota</th><th>Plik</th><th className="num">Wiersz</th>
              </tr>
            </thead>
            <tbody>
              {lines.lines.map((l, i) => (
                <tr key={i}>
                  <td className="mono">{l.wbsElement}</td>
                  <td className="mono">{l.costElement}</td>
                  <td className="mono">{l.period}</td>
                  <td className="mono">{l.createdOn}</td>
                  <td>{l.costElementName}</td>
                  <td>{l.name}</td>
                  <td>{l.partner}</td>
                  <td className="mono">{l.purchaseOrder}</td>
                  <td className="mono">{l.invoice}</td>
                  <td className="mono">{l.order}</td>
                  <td className="num mono">{l.quantity == null ? '' : formatNumber(l.quantity)}</td>
                  <td className="num mono">{l.amount == null ? '' : formatNumber(l.amount)}</td>
                  <td>{l.fileName}</td>
                  <td className="num mono">{l.rowNumber}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

/** Macierz kontrola × ostatnie uruchomienia; komórka → okno z wynikami (akcje przy każdym wyniku). */
function Matrix({ code, details }: { code: string; details: RunDetailsView }) {
  const [cell, setCell] = useState<{ pinId: number; check: string } | null>(null);
  if (details.matrix.length === 0) return <p className="muted">Brak zakończonych uruchomień z wynikami kontroli.</p>;
  return (
    <>
      <p className="muted">Kontrola × ostatnie uruchomienia (od najstarszego). Kliknij komórkę, aby zobaczyć wyniki.</p>
      <div className="rd-scroll">
        <table className="rd-table rd-matrix">
          <thead>
            <tr>
              <th>Kontrola</th>
              {details.matrixColumns.map((c) => (
                <th key={c.pinId} title={c.detail} className={c.pinId === details.pinId ? 'is-current' : ''}>{c.label}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {details.matrix.map((row) => (
              <tr key={row.check}>
                <th scope="row">{row.check}</th>
                {row.cells.map((c) => (
                  <td key={c.pinId} className={`rd-cell is-${c.level ?? 'none'}${c.pinId === details.pinId ? ' is-current' : ''}`}>
                    {c.level ? (
                      <button type="button" onClick={() => setCell({ pinId: c.pinId, check: row.check })} title={`${row.check} – wyniki`}>
                        {c.text}
                      </button>
                    ) : (
                      <span className="muted">{c.text}</span>
                    )}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {cell && <CellDialog code={code} pinId={cell.pinId} check={cell.check} onClose={() => setCell(null)} />}
    </>
  );
}

function CellDialog({ code, pinId, check, onClose }: { code: string; pinId: number; check: string; onClose: () => void }) {
  const q = useBridgeQuery('Runs.Cell', { project: code, pinId, check });
  return (
    <Modal open wide title={q.data?.title ?? check} onClose={onClose}>
      {q.loading && !q.data && <LoadingIndicator label="Wczytywanie wyników…" />}
      {q.error && <Alert tone="error" title="Nie udało się wczytać wyników">{q.error.message}</Alert>}
      {q.data && (q.data.issues.length === 0 ? <p className="muted">Brak wyników.</p> : (
        <ul className="rd-issues">
          {q.data.issues.map((i: RunIssueItem) => (
            <li key={i.id}>
              <StatusBadge tone={LEVEL_TONE[i.level] ?? 'neutral'} label={i.level} />
              {i.element && <span className="mono">{i.element}</span>}
              <span className="rd-issues__msg">{i.message}</span>
              {i.amount != null && <span className="mono num">{formatNumber(i.amount)}</span>}
              <LinkActions code={code} changes={i.changes} fix={i.fix} />
            </li>
          ))}
        </ul>
      ))}
    </Modal>
  );
}

/** „Otwórz zamknięcie” zamrożonego okresu – z komentarzem (zapis w historii przebiegu). */
function ReopenDialog({ code, pinId, text, onClose, onDone }: { code: string; pinId: number; text: string; onClose: () => void; onDone: () => void }) {
  const { notify, notifyError } = useNotify();
  const [comment, setComment] = useState('');
  const [busy, setBusy] = useState(false);
  const run = async () => {
    setBusy(true);
    try {
      const r = await bridge().call('Runs.Reopen', { project: code, pinId, comment: comment.trim() }, { timeoutMs: 300_000 });
      notify({ tone: r.started ? 'info' : 'warning', title: r.started ? 'Otwieranie zamknięcia' : 'Nie otwarto', message: r.message });
      if (r.started) onDone();
    } catch (error) {
      notifyError('Nie udało się otworzyć zamknięcia', error);
    } finally {
      setBusy(false);
    }
  };
  return (
    <Modal open title="Otwórz zamknięcie okresu" onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Anuluj</Button>
          <Button variant="danger" icon="refresh" busy={busy} disabled={!comment.trim()} onClick={() => void run()}>Otwórz zamknięcie</Button>
        </>
      }>
      <p>{text}</p>
      <p className="muted">Przebieg tygodnia przestanie być zamrożony – zmiany i nowe uruchomienia będą znów możliwe. Komentarz trafi do historii przebiegu.</p>
      <label className="run-comment">
        <span>Komentarz (wymagany) – dlaczego otwierasz zamknięcie?</span>
        <textarea value={comment} onChange={(e) => setComment(e.target.value)} rows={3} />
      </label>
    </Modal>
  );
}
