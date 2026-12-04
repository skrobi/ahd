import { useEffect, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { ObjectivesIssue } from '../../../bridge/contracts/objectives';
import type { WizardBasicsView, WizardCreateResult, WizardDictionariesView, WizardFoldersView, WizardStart, WizardSummaryView } from '../../../bridge/contracts/wizard';
import { navigate } from '../../../router/router';
import { Alert, Button, EmptyState, LoadingIndicator, PageHeader, useNotify } from '../../../ui/components';
import { Icon } from '../../../ui/icons';
import { localIssues, type Tree } from '../objectives/tree';
import { IssueList } from './IssueList';
import { ObjectivesEditor } from './ObjectivesEditor';
import { STEPS, hasErrors, n2 } from './wizard';
import './wizard.css';

const LONG = { timeoutMs: 600_000 };

/**
 * Kreator programu (#/projects/new) – zastępuje okno kreatora WPF. Kroki: dane podstawowe, Performance Objectives, słowniki
 * programu (pliki), foldery na dysku sieciowym, podsumowanie z bazą analityczną i utworzeniem programu. Stan plików słowników
 * i bazy analitycznej trzyma C# (WizardApi); nakładka – ekran (wysyłana przy każdej kontroli).
 */
export function WizardScreen() {
  const { notify, notifyError } = useNotify();
  const [start, setStart] = useState<WizardStart | null>(null);
  const [startError, setStartError] = useState<string | null>(null);
  const [step, setStep] = useState(0);
  const [busy, setBusy] = useState<string | null>(null);
  const [status, setStatus] = useState('');

  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [type, setType] = useState('');
  const [currencySet, setCurrencySet] = useState('');
  const [runTemplate, setRunTemplate] = useState<string | null>(null);
  const [basics, setBasics] = useState<WizardBasicsView | null>(null);
  const [tried, setTried] = useState(false);

  const [tree, setTree] = useState<Tree>([]);
  const [poStatus, setPoStatus] = useState('');
  const [poIssues, setPoIssues] = useState<ObjectivesIssue[]>([]);

  const [dicts, setDicts] = useState<WizardDictionariesView | null>(null);
  const [folders, setFolders] = useState<WizardFoldersView | null>(null);
  const [summary, setSummary] = useState<WizardSummaryView | null>(null);
  const [outcome, setOutcome] = useState<WizardCreateResult | null>(null);
  const created = !!outcome?.created;

  useEffect(() => {
    bridge()
      .call('Wizard.Start', undefined, LONG)
      .then((s) => {
        setStart(s);
        setCurrencySet(s.currencySets[0]?.value ?? '');
        setRunTemplate(s.runTemplates[0]?.value ?? null);
      })
      .catch((e: unknown) => setStartError(e instanceof Error ? e.message : String(e)));
  }, []);

  // Kontrola danych podstawowych na bieżąco (kod kanoniczny, istniejące programy, podgląd folderów).
  useEffect(() => {
    if (!start) return;
    setStatus('');
    const timer = window.setTimeout(() => {
      bridge().call('Wizard.CheckBasics', { code, name, type }).then(setBasics).catch(() => undefined);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [start, code, name, type]);

  // Kontrola nakładki (elementy CES innych programów – C#; puste nazwy i duplikaty – ekran).
  useEffect(() => {
    if (!start || step !== 1) return;
    const timer = window.setTimeout(() => {
      const local: ObjectivesIssue[] = localIssues(tree).map((i) => ({ level: 'error', message: i.message, element: tree.find((n) => n.key === i.key)?.wbsElement ?? tree.find((n) => n.key === i.key)?.name ?? null }));
      bridge().call('Wizard.ValidateObjectives', { code, nodes: tree }).then((r) => setPoIssues([...local, ...r])).catch(() => setPoIssues(local));
    }, 300);
    return () => window.clearTimeout(timer);
  }, [start, step, tree, code]);

  const run = async <T,>(label: string, action: () => Promise<T>, onError = 'Nie udało się'): Promise<T | undefined> => {
    setBusy(label);
    try {
      return await action();
    } catch (e) {
      notifyError(onError, e);
      return undefined;
    } finally {
      setBusy(null);
    }
  };

  const chooseType = (t: string) => {
    setType(t);
    if (start) setRunTemplate(start.defaultRun[t] ?? start.runTemplates[0]?.value ?? null);
  };

  const enter = (next: number) => {
    setStep(next);
    setStatus('');
    if (next === 2) void run('Wczytywanie słowników…', () => bridge().call('Wizard.Dictionaries', { code, nodes: tree }, LONG)).then((d) => d && setDicts(d));
    if (next === 3) void run('Sprawdzanie folderów na dysku sieciowym…', () => bridge().call('Wizard.Folders', { code }, LONG)).then((f) => f && setFolders(f));
    if (next === 4) {
      setSummary(null);
      void run('Przygotowanie podsumowania i bazy analitycznej…', () => bridge().call('Wizard.Summary', { code, name, type, currencySet, nodes: tree }, LONG)).then((s) => s && setSummary(s));
    }
  };

  // Dalej z kroku 1 – tylko przy poprawnych danych podstawowych (kontrola przy kliknięciu; kod kanoniczny w kolejnych krokach).
  const next = async () => {
    if (step === 0) {
      const checked = await run('Sprawdzanie danych podstawowych…', () => bridge().call('Wizard.CheckBasics', { code, name, type }));
      if (!checked) return;
      setBasics(checked);
      setTried(true);
      if (hasErrors(checked.issues)) return setStatus('Popraw dane podstawowe programu.');
      setCode(checked.code);
    }
    enter(step + 1);
  };

  const importObjectives = async () => {
    const r = await run('Wczytywanie eksportu SAP…', () => bridge().call('Wizard.ImportObjectives', { code, nodes: tree }, LONG), 'Nie udało się wczytać pliku');
    if (!r) return;
    if (r.done && r.nodes) setTree(r.nodes);
    setPoStatus(r.message);
  };

  const dictCall = async (method: 'Wizard.LoadDictionary' | 'Wizard.RemoveDictionary' | 'Wizard.LoadWorkbook', dictionary?: string) => {
    const params = { code, nodes: tree, dictionary: dictionary ?? '' };
    const d = await run('Wczytywanie słownika…', () => bridge().call(method, params, LONG));
    if (d) setDicts(d);
  };

  const fileAction = async (label: string, call: () => Promise<{ done: boolean; message: string }>) => {
    const r = await run(label, call);
    if (r) notify({ tone: r.done ? 'ok' : 'info', title: r.message });
  };

  const create = async () => {
    const r = await run(`Tworzenie programu ${code}: zapis w bazie, słowniki, foldery…`, () =>
      bridge().call('Wizard.Create', { code, name, type, currencySet, runTemplate, nodes: tree }, LONG),
    );
    if (!r) return;
    setOutcome(r);
    setStatus(r.message);
    if (r.created) notify({ tone: 'ok', title: r.message });
  };

  const cancel = () => {
    if (!created && (code || name || tree.length > 0) && !window.confirm('Zamknąć kreator? Wprowadzone dane nie zostaną zapisane.')) return;
    navigate('/projects');
  };

  if (startError) {
    return (
      <div className="ui-page">
        <PageHeader title="Nowy program" back={{ to: '/projects', label: 'Programy' }} />
        <Alert tone="error" title="Nie udało się uruchomić kreatora">{startError}</Alert>
      </div>
    );
  }
  if (!start) return <LoadingIndicator label="Uruchamianie kreatora…" />;

  return (
    <div className="ui-page wz">
      <PageHeader title="Nowy program" subtitle="Kreator: dane podstawowe, Performance Objectives, słowniki programu, foldery i utworzenie programu." back={{ to: '/projects', label: 'Programy' }} />
      {start.problem && <Alert tone="warning" title="Kontrole mogą być niepełne">{start.problem}</Alert>}
      <ol className="wz-steps" aria-label="Kroki kreatora">
        {STEPS.map((title, i) => (
          <li key={title} className={i === step ? 'is-current' : i < step ? 'is-done' : undefined} aria-current={i === step ? 'step' : undefined}>
            <span className="wz-steps__no">{i < step ? <Icon name="check" /> : i + 1}</span>
            {title}
          </li>
        ))}
      </ol>

      <section className="ui-card wz-body">
        {step === 0 && (
          <div className="ui-stack wz-basics">
            <div className="wz-row">
              <label className="wz-field">
                <span>Kod programu</span>
                <input className="ui-input mono" value={code} maxLength={20} onChange={(e) => setCode(e.target.value.toUpperCase())} autoFocus />
              </label>
              <label className="wz-field ui-grow">
                <span>Nazwa</span>
                <input className="ui-input" value={name} maxLength={200} onChange={(e) => setName(e.target.value)} />
              </label>
            </div>
            <fieldset className="wz-types">
              <legend>Typ programu EV</legend>
              {start.types.map((t) => (
                <label key={t.value} className={`wz-type${type === t.value ? ' is-selected' : ''}`}>
                  <input type="radio" name="type" value={t.value} checked={type === t.value} onChange={() => chooseType(t.value)} />
                  <strong>{t.label}</strong>
                  {t.description && <span className="muted">{t.description}</span>}
                </label>
              ))}
            </fieldset>
            <div className="wz-row">
              <label className="wz-field ui-grow" title="Kolumna waluty i kwoty raportu ACTUALS, w których program liczy ACWP, raport kosztów, ETC Cost i EAC. Zmiana później – Konfiguracja → „Parametry programu”.">
                <span>Waluta kosztów (zestaw walutowy ACTUALS)</span>
                <select className="ui-input" value={currencySet} onChange={(e) => setCurrencySet(e.target.value)}>
                  {start.currencySets.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
                </select>
              </label>
              <label className="wz-field ui-grow" title="Szablon przebiegu (ekran Przebiegi): etapy i kontrole uruchamiane na ekranie programu. Domyślnie – szablon domyślny dla typu programu.">
                <span>Przebieg</span>
                {start.runTemplates.length > 0 ? (
                  <select className="ui-input" value={runTemplate ?? ''} onChange={(e) => setRunTemplate(e.target.value)}>
                    {start.runTemplates.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
                  </select>
                ) : (
                  <span className="muted">Brak szablonów przebiegów – program użyje definicji wbudowanej (szablony – ekran Przebiegi).</span>
                )}
              </label>
            </div>
            {/* Problemy po wpisaniu danych albo po „Dalej” – pusty formularz bez listy błędów. */}
            <IssueList issues={tried || code || name || type ? (basics?.issues ?? []) : []} />
            {basics?.folderPreview && (
              <p className="muted wz-note">Folder programu: <span className="mono">{basics.folderPreview}</span></p>
            )}
          </div>
        )}

        {step === 1 && (
          <ObjectivesEditor
            tree={tree}
            onChange={(t, message) => {
              setTree(t);
              if (message !== undefined) setPoStatus(message);
            }}
            mappingInfo={start.mappingInfo}
            status={poStatus}
            issues={poIssues}
            importing={busy !== null}
            onImport={importObjectives}
          />
        )}

        {step === 2 && (
          <div className="ui-stack">
            <div className="ui-toolbar">
              <p className="muted wz-note ui-grow">
                Słowniki programu wczytuje się z plików Excel (jeden skoroszyt z arkuszami jak w szablonie albo każdy słownik osobno). Szablon zawiera elementy P1S z zakresu nakładki. Słowniki można też uzupełnić później na ekranie programu.
              </p>
              <Button icon="download" onClick={() => fileAction('Zapisywanie szablonu…', () => bridge().call('Wizard.DownloadTemplate', { code, nodes: tree }, LONG))}>Pobierz szablon Excel</Button>
              <Button variant="primary" icon="file" disabled={created} onClick={() => dictCall('Wizard.LoadWorkbook')}>Wczytaj skoroszyt (wszystkie arkusze)</Button>
            </div>
            {dicts?.message && <Alert tone="info">{dicts.message}</Alert>}
            {!dicts && busy && <LoadingIndicator label={busy} inline />}
            {dicts && (
              <>
                <div className="wz-dicts">
                  {dicts.dictionaries.map((d) => (
                    <article key={d.code} className={`wz-dict${d.errors > 0 ? ' has-errors' : ''}`}>
                      <header>
                        <strong>{d.name}</strong>
                        {d.stored ? (
                          <span className="wz-dict__actions">
                            <Button size="sm" icon="file" disabled={created} onClick={() => dictCall('Wizard.LoadDictionary', d.code)}>Wczytaj</Button>
                            <Button size="sm" icon="x" disabled={created || !d.file} onClick={() => dictCall('Wizard.RemoveDictionary', d.code)}>Usuń</Button>
                          </span>
                        ) : (
                          <span className="muted">z nakładki</span>
                        )}
                      </header>
                      {d.file ? <p className="mono wz-note">{d.file}</p> : d.stored && <p className="muted wz-note">Nie wczytano – słownik pusty (można uzupełnić później).</p>}
                      {d.summary && <p className="wz-note">{d.summary}{d.errors > 0 && <strong className="wz-error"> · błędy: {d.errors}</strong>}</p>}
                      <IssueList issues={d.issues} />
                      {d.lines.length > 0 && <pre className="wz-lines">{d.lines.join('\n')}</pre>}
                    </article>
                  ))}
                </div>
                <h3 className="ui-section-title">Słowniki globalne</h3>
                <table className="wz-table">
                  <thead><tr><th>Słownik</th><th className="num">Wiersze</th><th>Ostatnia zmiana</th></tr></thead>
                  <tbody>
                    {dicts.globals.map((g) => <tr key={g.name}><td>{g.name}</td><td className="num">{g.rows.toLocaleString('pl-PL')}</td><td>{g.lastChange}</td></tr>)}
                  </tbody>
                </table>
              </>
            )}
          </div>
        )}

        {step === 3 && (
          <div className="ui-stack">
            {!folders && busy && <LoadingIndicator label={busy} inline />}
            {folders && (
              <>
                <h3 className="ui-section-title">Foldery programu na dysku sieciowym</h3>
                {folders.preview ? <pre className="wz-lines">{folders.preview}</pre> : <p className="muted wz-note">Podaj kod programu w kroku 1.</p>}
                <IssueList issues={folders.checks} />
                <h3 className="ui-section-title">Zgłoszenie do IT (dostęp CAM)</h3>
                <div className="wz-it">
                  <textarea className="ui-input" readOnly value={folders.itRequest} rows={5} />
                  <Button icon="file" onClick={() => navigator.clipboard?.writeText(folders.itRequest).then(() => notify({ tone: 'ok', title: 'Skopiowano zgłoszenie' }))}>Kopiuj</Button>
                </div>
              </>
            )}
          </div>
        )}

        {step === 4 && (
          <div className="ui-stack">
            {!summary && busy && <LoadingIndicator label={busy} inline />}
            {summary && (
              <>
                <p className="wz-summary">{summary.text}</p>
                <IssueList issues={summary.checks} />
                <div className="ui-toolbar">
                  <h3 className="ui-section-title ui-grow">Baza analityczna · nakładka ↔ WP ↔ CAM ↔ budżet ↔ harmonogram</h3>
                  <Button icon="download" onClick={() => fileAction('Zapisywanie bazy analitycznej…', () => bridge().call('Wizard.ExportAnalytic', { code }, LONG))}>Pobierz (xlsx)</Button>
                </div>
                {summary.rows.length === 0 ? (
                  <EmptyState title="Brak bazy analitycznej" description="Nakładka jest pusta – dodaj elementy CES w kroku 2." />
                ) : (
                  <div className="wz-scroll">
                    <table className="wz-table">
                      <thead>
                        <tr>
                          <th>Węzeł nakładki</th><th>Element CES</th><th>P1S</th><th>WP</th><th>CAM</th>
                          <th className="num">BAC HOURS</th><th className="num">BAC MATERIAL</th><th>Start</th><th>Koniec</th><th>Braki</th>
                        </tr>
                      </thead>
                      <tbody>
                        {summary.rows.map((r, i) => (
                          <tr key={i} className={r.isVirtual ? 'is-virtual' : undefined}>
                            <td style={{ paddingLeft: 8 + r.depth * 16 }}>{r.name}</td>
                            <td className="mono">{r.wbsElement}</td>
                            <td className="mono">{r.p1s}</td>
                            <td>{r.wps}</td>
                            <td>{r.cams}</td>
                            <td className="num">{r.isVirtual ? '' : n2(r.bacHours)}</td>
                            <td className="num">{r.isVirtual ? '' : n2(r.bacMaterial)}</td>
                            <td>{r.start}</td>
                            <td>{r.finish}</td>
                            <td className="wz-warn">{r.gap}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                <p className="wz-note"><strong>{summary.totals}</strong></p>
                <h3 className="ui-section-title">Wg CAM</h3>
                <table className="wz-table">
                  <thead><tr><th>CAM</th><th className="num">WP</th><th className="num">BAC HOURS</th><th className="num">BAC MATERIAL</th><th>Start</th><th>Koniec</th></tr></thead>
                  <tbody>
                    {summary.byCam.map((c) => (
                      <tr key={c.cam}><td>{c.cam}</td><td className="num">{c.wps}</td><td className="num">{n2(c.bacHours)}</td><td className="num">{n2(c.bacMaterial)}</td><td>{c.start}</td><td>{c.finish}</td></tr>
                    ))}
                  </tbody>
                </table>
                <p className="muted wz-note">Kwoty BAC MATERIAL w walucie: {summary.currency}.</p>
              </>
            )}
            {outcome && (
              <div className="ui-stack">
                {outcome.steps.length > 0 && (
                  <ul className="wz-created">
                    {outcome.steps.map((s) => <li key={s}><Icon name="check" /> {s}</li>)}
                  </ul>
                )}
                <IssueList issues={outcome.issues} />
              </div>
            )}
          </div>
        )}
      </section>

      <footer className="wz-footer">
        <span className={`wz-status${busy ? ' is-busy' : ''}`}>{busy ?? status}</span>
        <Button onClick={cancel} disabled={!!busy}>{created ? 'Zamknij' : 'Anuluj'}</Button>
        <Button icon="back" disabled={step === 0 || created || !!busy} onClick={() => enter(step - 1)}>Wstecz</Button>
        {step < STEPS.length - 1 && <Button variant="primary" icon="next" disabled={!!busy} onClick={next}>Dalej</Button>}
        {step === STEPS.length - 1 && !created && <Button variant="primary" icon="sparkle" disabled={!!busy || !summary} onClick={create}>Utwórz program</Button>}
        {created && <Button variant="primary" icon="external" onClick={() => navigate(`/projects/${encodeURIComponent(outcome!.code)}`)}>Przejdź do programu</Button>}
      </footer>
    </div>
  );
}
