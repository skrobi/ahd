import { useEffect, useMemo, useState } from 'react';
import type { ImportFile } from '../../bridge/contracts/import';
import { buildHref } from '../../router/match';
import {
  Alert,
  Button,
  DataTable,
  EmptyState,
  FilterPanel,
  LoadingIndicator,
  PageHeader,
  Pagination,
  ProgressBar,
  SearchInput,
  StatusBadge,
  type Column,
  type FilterValue,
} from '../../ui/components';
import { formatDateTime, formatDuration } from '../../ui/format';
import { countBy, filterRows, paginate, searchRows, sortRows, type SortState } from '../../ui/table';
import { fileStage, formatSize, stageView, statusDetail, type FileStage } from './importStatus';
import type { ImportSession } from './useImportSession';

type Row = ImportFile & { status: string; stage: FileStage };

const columns: Column<Row>[] = [
  { key: 'fileName', header: 'Plik', sortValue: (r) => r.fileName, render: (r) => <span className="import-file__name">{r.fileName}</span>, wrap: true },
  { key: 'location', header: 'Lokalizacja', sortValue: (r) => r.location },
  { key: 'recognition', header: 'Rozpoznany jako', sortValue: (r) => r.recognition, render: (r) => (r.recognition ? <span className="mono">{r.recognition}</span> : <span className="muted">–</span>) },
  { key: 'modified', header: 'Zmodyfikowano', sortValue: (r) => new Date(r.modified), render: (r) => formatDateTime(r.modified) },
  { key: 'size', header: 'Rozmiar', align: 'right', sortValue: (r) => r.size, render: (r) => formatSize(r.size) },
  {
    key: 'status',
    header: 'Status',
    sortValue: (r) => stageView[r.stage].label,
    wrap: true,
    render: (r) => (
      <div className="import-file__status">
        <StatusBadge {...stageView[r.stage]} />
        <span className="muted">{statusDetail(r.status)}</span>
      </div>
    ),
  },
];

const PAGE_SIZE = 50;

/** Widok „Źródła i import”: akcje, stan operacji z postępem, lokalizacje, pliki ze statusem. */
export function SourcesView({ session }: { session: ImportSession }) {
  const { busy, check, live } = session;
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({ match: ['matching'] });
  const [sort, setSort] = useState<SortState>(null);
  const [page, setPage] = useState(1);
  const [, tick] = useState(0);

  // Czas trwania operacji odświeżany co sekundę.
  useEffect(() => {
    if (busy !== 'import') return;
    const timer = setInterval(() => tick((t) => t + 1), 1000);
    return () => clearInterval(timer);
  }, [busy]);

  const rows = useMemo<Row[]>(() => {
    const byKey = new Map<string, Row>();
    for (const f of check?.files ?? []) {
      const status = live.get(`${f.location}/${f.fileName}`)?.status ?? f.note;
      byKey.set(`${f.location}/${f.fileName}`, { ...f, status, stage: fileStage(status) });
    }
    for (const f of live.values())
      if (!byKey.has(`${f.location}/${f.fileName}`))
        byKey.set(`${f.location}/${f.fileName}`, { location: f.location, fileName: f.fileName, size: 0, modified: '', recognition: '', note: '', matches: true, status: f.status, stage: fileStage(f.status) });
    return [...byKey.values()];
  }, [check, live]);

  const searched = useMemo(() => searchRows(rows, query, (r) => [r.fileName, r.location, r.recognition, r.status]), [rows, query]);
  const filtered = useMemo(
    () => filterRows(searched, filters, (r, k) => (k === 'match' ? (r.matches ? 'matching' : 'other') : k === 'stage' ? r.stage : r.location)),
    [searched, filters],
  );
  // Domyślnie: pliki w toku i z błędem najpierw, potem najnowsze.
  const order: FileStage[] = ['running', 'error', 'toImport', 'cancelled', 'imported', 'unrecognized', 'toSkip', 'skipped', 'duplicate', 'other'];
  const sorted = useMemo(
    () =>
      sort
        ? sortRows(filtered, columns.find((c) => c.key === sort.key)?.sortValue, sort.direction)
        : [...filtered].sort((a, b) => order.indexOf(a.stage) - order.indexOf(b.stage) || (b.modified > a.modified ? 1 : -1)),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [filtered, sort],
  );
  const current = paginate(sorted, page, PAGE_SIZE);
  const stageCounts = countBy(searched.filter((r) => filters.match?.length !== 1 || (filters.match[0] === 'matching') === r.matches), (r) => r.stage);
  const matchCounts = countBy(searched, (r) => (r.matches ? 'matching' : 'other'));
  const locationCounts = countBy(searched, (r) => r.location);
  const update = <T,>(setter: (value: T) => void) => (value: T) => {
    setter(value);
    setPage(1);
  };

  const checkedLocation = (name: string) => check?.locations.find((l) => l.name === name);
  const elapsed = session.startedAt ? (Date.now() - Date.parse(session.startedAt)) / 1000 : null;
  const result = session.result;
  const disabled = busy !== null || session.runningElsewhere !== null;

  return (
    <div className="import-sources">
      <PageHeader
        title="Import RABIT"
        subtitle="Pliki z lokalizacji RABIT (SharePoint) i folderu Do_importu → dane w bazie. Import ocenia każdy plik od nowa; pliki bez zmian są pomijane."
        actions={
          <>
            <Button icon="search" onClick={session.checkSources} disabled={disabled} busy={busy === 'sprawdzanie źródeł'}>
              Sprawdź źródła
            </Button>
            {busy === 'import' ? (
              <Button variant="danger" icon="stop" onClick={session.cancel}>
                Anuluj import
              </Button>
            ) : (
              <Button variant="primary" icon="download" onClick={session.runImport} disabled={disabled}>
                Importuj
              </Button>
            )}
          </>
        }
      />

      {session.loadError && (
        <Alert tone="error" title="Nie udało się odczytać stanu importu" action={<Button onClick={session.reload}>Ponów</Button>}>
          {session.loadError}
        </Alert>
      )}
      {session.runningElsewhere && (
        <Alert tone="warning" title="Trwa import innej osoby" action={<Button onClick={session.reload}>Sprawdź ponownie</Button>}>
          {session.runningElsewhere} – poczekaj na jego zakończenie. Importy źródeł projektów działają równolegle.
        </Alert>
      )}
      {session.failure && <Alert tone="warning" title="Operacja nie wykonana">{session.failure}</Alert>}

      {busy === 'import' && (
        <section className="ui-card import-run" aria-live="polite">
          <div className="import-run__head">
            <StatusBadge tone="running" label="Import w toku" />
            <strong>{session.batchId ? `Import #${session.batchId}` : 'Przygotowanie'}</strong>
            <span className="muted">{elapsed !== null ? formatDuration(elapsed) : ''}</span>
            <span className="ui-grow" />
            {session.progress.total > 0 && (
              <span className="mono">
                {session.progress.done} / {session.progress.total} plików
              </span>
            )}
          </div>
          <ProgressBar label="Postęp importu" value={session.progress.total > 0 ? session.progress.done / session.progress.total : undefined} />
          <div className="import-run__message">{session.message || 'Trwa…'}</div>
        </section>
      )}
      {busy === 'sprawdzanie źródeł' && <LoadingIndicator label={session.message || 'Sprawdzanie źródeł…'} />}

      {result && !busy && (
        <Alert
          tone={result.notStarted ? 'warning' : result.cancelled ? 'warning' : result.errors > 0 ? 'error' : 'ok'}
          title={result.notStarted ? 'Import nie rozpoczęty' : `Import #${result.batchId} ${result.cancelled ? 'przerwany' : 'zakończony'}`}
          action={
            !result.notStarted && (
              <a className="ui-btn ui-btn--sm" href={buildHref(`/import/history/${result.batchId}`)}>
                Szczegóły importu
              </a>
            )
          }
        >
          {result.notStarted ?? (
            <div className="import-result">
              <span>
                <strong>{result.imported}</strong> zaimportowane
              </span>
              <span>
                <strong>{result.skipped}</strong> pominięte
              </span>
              <span>
                <strong>{result.duplicates}</strong> duplikaty
              </span>
              <span>
                <strong>{result.unrecognized}</strong> nierozpoznane
              </span>
              <span>
                <strong>{result.errors}</strong> z błędem
              </span>
            </div>
          )}
          {result.issues.length > 0 && (
            <ul className="import-issues">
              {result.issues.map((issue, i) => (
                <li key={i}>
                  <StatusBadge tone={issue.level === 'error' ? 'error' : 'warning'} label={issue.level === 'error' ? 'Błąd' : 'Ostrzeżenie'} />
                  {issue.element && <span className="mono">{issue.element}</span>} {issue.message}
                </li>
              ))}
            </ul>
          )}
        </Alert>
      )}

      <section>
        <h2 className="ui-section-title">Źródła plików</h2>
        <div className="import-locations">
          {session.locations.map((location) => {
            const checked = checkedLocation(location.name);
            return (
              <div key={location.name} className={`ui-card import-location${checked && !checked.accessible ? ' is-unavailable' : ''}`}>
                <div className="import-location__head">
                  <strong>{location.name}</strong>
                  <span className="phase-card__tag">{location.isManualFolder ? 'folder ręczny' : 'SharePoint'}</span>
                  <span className="ui-grow" />
                  {checked ? (
                    <StatusBadge tone={checked.accessible ? 'ok' : 'error'} label={checked.accessible ? 'Dostępna' : 'Brak dostępu'} />
                  ) : (
                    <StatusBadge tone="neutral" label="Nie sprawdzono" />
                  )}
                </div>
                <div className="import-location__path mono" title={location.path}>
                  {location.configuredPath}
                </div>
                {checked && <div className={checked.accessible ? 'muted' : 'import-location__error'}>{checked.status}</div>}
              </div>
            );
          })}
          {session.loaded && session.locations.length === 0 && <EmptyState title="Brak aktywnych lokalizacji" description="Lokalizacje RABIT ustawia się w Administracji." />}
        </div>
      </section>

      <section className="import-files">
        <div className="import-files__head">
          <h2 className="ui-section-title">Pliki</h2>
          {check && <span className="muted">sprawdzone {formatDateTime(check.checkedAt)}</span>}
        </div>
        {rows.length === 0 ? (
          <div className="ui-card">
            <EmptyState
              icon="search"
              title={busy ? 'Trwa sprawdzanie…' : 'Źródła nie zostały jeszcze sprawdzone'}
              description="„Sprawdź źródła” pokaże pliki w lokalizacjach i to, co zrobi z nimi import – bez importowania."
              action={!busy && <Button onClick={session.checkSources} disabled={disabled}>Sprawdź źródła</Button>}
            />
          </div>
        ) : (
          <>
            <div className="ui-toolbar">
              <SearchInput value={query} onChange={update(setQuery)} placeholder="Szukaj: plik, lokalizacja, źródło, status" />
            </div>
            <div className="ui-toolbar">
              <FilterPanel
                value={filters}
                onChange={update(setFilters)}
                groups={[
                  {
                    key: 'match',
                    label: 'Pliki',
                    options: [
                      { value: 'matching', label: 'Pasujące do definicji', count: matchCounts.matching ?? 0 },
                      { value: 'other', label: 'Pozostałe', count: matchCounts.other ?? 0 },
                    ],
                  },
                  {
                    key: 'stage',
                    label: 'Status',
                    options: (Object.keys(stageView) as FileStage[])
                      .filter((s) => stageCounts[s])
                      .map((s) => ({ value: s, label: stageView[s].label, count: stageCounts[s] })),
                  },
                  { key: 'location', label: 'Lokalizacja', options: Object.keys(locationCounts).map((l) => ({ value: l, label: l, count: locationCounts[l] })) },
                ]}
              />
            </div>
            <DataTable
              label="Pliki w lokalizacjach"
              columns={columns}
              rows={current.rows}
              rowKey={(r) => `${r.location}/${r.fileName}`}
              sort={sort}
              onSortChange={update(setSort)}
              empty={<EmptyState title="Żaden plik nie spełnia warunków" action={<Button onClick={() => { setQuery(''); setFilters({}); }}>Pokaż wszystkie</Button>} />}
            />
            <Pagination {...current} onPage={setPage} />
          </>
        )}
      </section>
    </div>
  );
}
