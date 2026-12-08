import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { KpiGroup, ProjectActionResult, ProjectOverview, ProjectStatusChip } from '../../bridge/contracts/projects';
import { useBridgeEvent, useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, EmptyState, LoadingIndicator, PageHeader, Sidebar, StatusBadge, useNotify, type SidebarItem, type Tone } from '../../ui/components';
import { navigate } from '../../router/router';
import { formatDateTime } from '../../ui/format';
import { Icon } from '../../ui/icons';
import { plural } from '../dashboard/dashboard';
import { DictionaryWorkspace } from '../dictionaries/DictionaryWorkspace';
import { RunTab } from './run/RunTab';
import { StructureTab } from './structure/StructureTab';
import { runName, runState, runStateView } from './projects';
import './project.css';

export type ProjectTab = 'indicators' | 'structure' | 'reports' | 'dictionaries' | 'configuration' | 'run' | 'folders';

/**
 * Ekran programu (ekran webowy modułu Projects): zakładki Wskaźniki, Struktura, Raporty, Słowniki programu, Konfiguracja, Przebieg,
 * Foldery w React (słowniki programu – edytor słowników jak ekran Słowniki, Dictionaries.* z kodem programu).
 */
export function ProjectScreen({ code, tab }: { code: string; tab: ProjectTab }) {
  // Przegląd bez budowy struktury: przebieg, jego etap i wskaźniki zapisane po ostatnim zakończonym przebiegu (szybki odczyt).
  const overview = useBridgeQuery('Projects.GetOverview', { code });
  useBridgeEvent('Projects.RunFinished', (e) => e.code === code && overview.reload());
  useBridgeEvent('Projects.IndicatorsSaved', (e) => e.code === code && overview.reload());
  const data = overview.data;
  const base = `/projects/${encodeURIComponent(code)}`;
  const items: SidebarItem[] = [
    { key: 'indicators', label: 'Wskaźniki', to: base, icon: 'activity' },
    { key: 'structure', label: 'Struktura', to: `${base}/structure`, icon: 'layers' },
    { key: 'reports', label: 'Raporty', to: `${base}/reports`, icon: 'file' },
    { key: 'dictionaries', label: 'Słowniki programu', to: `${base}/dictionaries`, icon: 'book' },
    { key: 'configuration', label: 'Konfiguracja', to: `${base}/configuration`, icon: 'settings' },
    { key: 'run', label: 'Przebieg', to: `${base}/run`, icon: 'pulse' },
    { key: 'folders', label: 'Foldery', to: `${base}/folders`, icon: 'folder' },
  ];
  const state = data ? runState(data.lastRun) : null;

  return (
    <div className="ui-page project">
      <PageHeader
        back={{ to: '/projects', label: 'Programy' }}
        title={data ? `${data.code} · ${data.name}` : code}
        status={state && <StatusBadge {...runStateView[state]} title="Stan ostatniego przebiegu" />}
        subtitle={data ? `${data.typeLabel} · utworzony ${formatDateTime(data.createdAt)} przez ${data.createdBy}` : undefined}
        actions={
          <Button icon="refresh" onClick={overview.reload} busy={overview.loading && !!data} title="Ponowny odczyt przebiegu i zapisanych wskaźników">
            Odśwież
          </Button>
        }
      />
      <Sidebar items={items} active={tab} label="Zakładki programu" horizontal />
      <div className="project__body">
        {overview.error && (
          <Alert tone="error" title={overview.error.code === 'NotFound' ? 'Nie ma takiego programu' : 'Nie udało się wczytać programu'}
            action={<Button onClick={overview.reload}>Ponów</Button>}>
            {overview.error.message}
          </Alert>
        )}
        {!data && overview.loading && <LoadingIndicator label="Wczytywanie programu…" />}
        {data && tab === 'indicators' && <IndicatorsTab data={data} runTo={`${base}/run`} structureTo={`${base}/structure`} />}
        {data && tab === 'structure' && <StructureTab code={code} />}
        {data && tab === 'reports' && <ReportsTab data={data} />}
        {data && tab === 'dictionaries' && <DictionaryWorkspace project={code} groups={['dictionaries']} />}
        {data && tab === 'configuration' && <DictionaryWorkspace project={code} groups={['configuration']} />}
        {data && tab === 'run' && <RunTab code={code} />}
        {data && tab === 'folders' && <FoldersTab data={data} onChanged={overview.reload} />}
      </div>
    </div>
  );
}

const chipTone: Record<ProjectStatusChip['tone'], Tone> = { neutral: 'neutral', warning: 'warning', error: 'error' };

function IndicatorsTab({ data, runTo, structureTo }: { data: ProjectOverview; runTo: string; structureTo: string }) {
  const run = data.lastRun;
  const state = runState(run);
  const ind = data.indicators;
  const s = ind?.structure;
  return (
    <div className="ui-stack">
      <div className="project-top">
        <section className={`ui-card project-run-card tone-${runStateView[state].tone}`}>
          <header className="project-card__head">
            <h2>Ostatni przebieg</h2>
            <StatusBadge {...runStateView[state]} />
            <span className="ui-grow" />
            <Button size="sm" icon="pulse" onClick={() => navigate(runTo)} title="Jak idzie przebieg, co znalazł, decyzje">
              Przebieg
            </Button>
          </header>
          {run ? (
            <>
              <div className="project-run-card__name">
                {runName(run)} <span className="muted">· {formatDateTime(run.finishedAt ?? run.startedAt)}</span>
              </div>
              {data.stage && <p className="project-run-card__stage">{data.stage}</p>}
              {!run.running && (
                <div className="project-run-card__counts">
                  <span className={run.errors > 0 ? 'is-error' : ''}>{plural(run.errors, 'błąd', 'błędy', 'błędów')}</span>
                  <span className={run.warnings > 0 ? 'is-warning' : ''}>{plural(run.warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')}</span>
                </div>
              )}
              {run.summary && <p className="muted project-run-card__summary">{run.summary}</p>}
            </>
          ) : (
            <p className="muted">Program nie ma jeszcze przebiegów – uruchomisz go na zakładce Przebieg.</p>
          )}
        </section>

        <section className="ui-card project-structure-card">
          <header className="project-card__head">
            <h2>Struktura</h2>
            <span className="ui-grow" />
            <Button size="sm" icon="layers" onClick={() => navigate(structureTo)} title="Struktura programu – podgląd i edycja">
              Struktura
            </Button>
          </header>
          {s ? (
            <>
              <div className="project-stats">
                <Stat value={s.wps} label="WP" />
                <Stat value={s.cams} label="CAM" />
                <Stat value={s.elementsWithoutWp} label="elementy bez WP" tone={s.elementsWithoutWp > 0 ? 'warning' : undefined} />
                <Stat value={s.wpsWithoutBudget} label="WP bez budżetu" tone={s.wpsWithoutBudget > 0 ? 'warning' : undefined} />
              </div>
              <div className="muted">Termin: {s.start ?? '—'} – {s.finish ?? '—'}</div>
            </>
          ) : (
            <p className="muted">Struktura w liczbach pojawi się po zakończonym przebiegu. Bieżącą strukturę zobaczysz na zakładce Struktura.</p>
          )}
        </section>
      </div>

      {ind ? (
        <>
          {ind.note && <Alert tone="info">{ind.note}</Alert>}
          <section className="ui-card ui-card__body">
            <h2>Skąd są dane</h2>
            <ul className="project-statuses">
              {ind.statuses.map((status) => (
                <StatusRow key={status.key} status={status} />
              ))}
            </ul>
          </section>

          {/* Grupy z 1–2 wskaźnikami obok siebie, większe – w pełnym wierszu. */}
          <div className="project-kpi-groups">
            {ind.kpis.map((group) => (
              <KpiSection key={group.name} group={group} />
            ))}
          </div>
          <p className="muted project-note">
            Wskaźniki z przebiegu {ind.runLabel} ({ind.runStatus}) – dane z {formatDateTime(ind.dataAt)}, zapisane {formatDateTime(ind.savedAt)} ({ind.savedBy}).
            Odświeżą się po zakończeniu kolejnego przebiegu. Wskaźniki EV (BCWS, BCWP, CPI, SPI, EAC) pojawią się po obliczeniu EV w przebiegu.
          </p>
        </>
      ) : (
        <section className="ui-card ui-card__body">
          <EmptyState
            icon="activity"
            title="Brak wskaźników – program nie ma jeszcze zakończonego przebiegu"
            description="Wskaźniki są liczone i zapisywane, gdy przebieg programu się zakończy. Uruchom albo dokończ przebieg na zakładce Przebieg."
            action={
              <Button icon="pulse" onClick={() => navigate(runTo)}>
                Policz teraz
              </Button>
            }
          />
        </section>
      )}
    </div>
  );
}

function Stat({ value, label, tone }: { value: number; label: string; tone?: 'warning' }) {
  return (
    <div className={`project-stat${tone ? ` is-${tone}` : ''}`}>
      <span className="project-stat__value">{value.toLocaleString('pl-PL')}</span>
      <span className="muted">{label}</span>
    </div>
  );
}

function StatusRow({ status }: { status: ProjectStatusChip }) {
  const [open, setOpen] = useState(false);
  return (
    <li className={`project-status project-status--${status.tone}`}>
      <button type="button" className="project-status__line" onClick={() => setOpen(!open)} aria-expanded={open}>
        <span className="ui-badge__dot" />
        <span className="ui-grow">{status.text}</span>
        {status.tone !== 'neutral' && <StatusBadge tone={chipTone[status.tone]} label={status.tone === 'error' ? 'błąd' : 'uwaga'} />}
        <Icon name={open ? 'up' : 'down'} />
      </button>
      {open && <p className="project-status__details">{status.details}</p>}
    </li>
  );
}

function KpiSection({ group }: { group: KpiGroup }) {
  return (
    <section className={group.tiles.length > 2 ? 'project-kpi-group is-wide' : 'project-kpi-group'}>
      <h2 className="ui-section-title">{group.name}</h2>
      <div className="project-kpis">
        {group.tiles.map((tile) => (
          <div key={tile.label} className={`ui-card project-kpi${tile.pending ? ' is-pending' : ''}`} title={tile.hint}>
            <span className="project-kpi__label">{tile.label}</span>
            <span className="project-kpi__value">{tile.value}</span>
            <span className="project-kpi__hint">{tile.hint}</span>
          </div>
        ))}
      </div>
    </section>
  );
}

function ReportsTab({ data }: { data: ProjectOverview }) {
  const reports = [
    {
      key: 'costs' as const,
      title: 'Raport kosztów',
      description: 'Koszty ostatniego importu ACTUALS: Project definition × Cost Element, ostatni okres i lata (PLN), bez wykluczeń programu.',
    },
    ...(data.hasBurdenReport
      ? [
          {
            key: 'casCosts' as const,
            title: 'Raport kosztów CES',
            description:
              'Raport kosztów z narzutami CAS w formułach Excela: kategorie według grupy narzutowej elementu kosztowego (słownik Cost Category), wskaźniki obowiązujące w okresie kolumny (słownik „Wskaźniki narzutu CAS”).',
          },
        ]
      : []),
  ];
  return (
    <div className="project-reports">
      {reports.map((r) => (
        <ReportCard key={r.key} code={data.code} report={r.key} title={r.title} description={r.description} />
      ))}
    </div>
  );
}

function ReportCard({ code, report, title, description }: { code: string; report: 'costs' | 'casCosts'; title: string; description: string }) {
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<ProjectActionResult | null>(null);
  const { notifyError } = useNotify();
  const run = async () => {
    setBusy(true);
    setResult(null);
    try {
      setResult(await bridge().call('Projects.ExportReport', { code, report }, { timeoutMs: 10 * 60_000 }));
    } catch (error) {
      notifyError(`${title} – nie udało się`, error);
    } finally {
      setBusy(false);
    }
  };
  return (
    <section className="ui-card project-report">
      <div className="project-report__icon">
        <Icon name="file" />
      </div>
      <div className="ui-grow">
        <h2>{title}</h2>
        <p className="muted">{description}</p>
        {result && (
          <Alert tone={result.done ? 'ok' : 'info'} title={result.done ? 'Zapisano raport' : 'Nie zapisano'}>
            {result.message}
            {result.path && <div className="mono project-path">{result.path}</div>}
          </Alert>
        )}
      </div>
      <Button variant="primary" icon="download" onClick={run} busy={busy}>
        Pobierz (Excel)
      </Button>
    </section>
  );
}

function FoldersTab({ data, onChanged }: { data: ProjectOverview; onChanged: () => void }) {
  const f = data.folders;
  const { notify, notifyError } = useNotify();
  const [busy, setBusy] = useState(false);
  const create = async () => {
    setBusy(true);
    try {
      const result = await bridge().call('Projects.CreateFolders', { code: data.code });
      notify({ tone: 'ok', title: 'Foldery programu', message: result.message });
      onChanged();
    } catch (error) {
      notifyError('Nie udało się utworzyć folderów', error);
    } finally {
      setBusy(false);
    }
  };
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(f.itRequest);
      notify({ tone: 'ok', title: 'Skopiowano treść zgłoszenia' });
    } catch {
      notify({ tone: 'warning', title: 'Nie udało się skopiować', message: 'Zaznacz tekst i skopiuj Ctrl+C.' });
    }
  };
  return (
    <div className="ui-stack">
      <section className="ui-card ui-card__body">
        <header className="project-card__head">
          <h2>Struktura folderów</h2>
          <StatusBadge tone={f.checkLevel === 'ok' ? 'ok' : f.checkLevel === 'error' ? 'error' : 'warning'} label={f.checkMessage} />
          <span className="ui-grow" />
          <Button icon="folder" onClick={create} busy={busy} disabled={f.checkLevel === 'ok'} title={f.checkLevel === 'ok' ? 'Wszystkie foldery istnieją' : undefined}>
            Utwórz brakujące foldery
          </Button>
        </header>
        <div className="mono project-path">{f.path}</div>
        <pre className="project-tree">{f.preview}</pre>
      </section>
      <section className="ui-card ui-card__body">
        <header className="project-card__head">
          <h2>Zgłoszenie do IT – dostęp CAM do folderu Zwrocone</h2>
          <span className="ui-grow" />
          <Button size="sm" onClick={copy}>
            Kopiuj
          </Button>
        </header>
        <p className="project-it">{f.itRequest}</p>
      </section>
      {data.lastRun === null && <EmptyState icon="info" title="Foldery wynikowe zapełnią się po przebiegach" description="Pliki dla Finansów, CAM i wyniki EV trafiają do podfolderów RRRR-MM." />}
    </div>
  );
}
