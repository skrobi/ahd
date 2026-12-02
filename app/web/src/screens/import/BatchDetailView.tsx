import { useEffect, useMemo, useRef, useState } from 'react';
import type { ImportSeenFile } from '../../bridge/contracts/import';
import { useBridgeQuery } from '../../bridge/hooks';
import { navigate } from '../../router/router';
import {
  Alert,
  Button,
  DataTable,
  EmptyState,
  Fields,
  FilterPanel,
  LoadingIndicator,
  PageHeader,
  SearchInput,
  StatusBadge,
  type Column,
  type FilterValue,
} from '../../ui/components';
import { formatDateTime, formatDuration, formatNumber } from '../../ui/format';
import { countBy, filterRows, searchRows, sortRows, type SortState } from '../../ui/table';
import { batchKind, batchView, decisionView, Decisions, durationSeconds, formatSize } from './importStatus';

const decision = (d: string) => decisionView[d] ?? { tone: 'neutral' as const, label: d };

const columns: Column<ImportSeenFile>[] = [
  { key: 'fileName', header: 'Plik', sortValue: (f) => f.fileName, render: (f) => <span className="import-file__name">{f.fileName}</span>, wrap: true },
  { key: 'location', header: 'Lokalizacja', sortValue: (f) => f.location },
  { key: 'decision', header: 'Decyzja', sortValue: (f) => decision(f.decision).label, render: (f) => <StatusBadge {...decision(f.decision)} /> },
  { key: 'source', header: 'Źródło', sortValue: (f) => f.sourceCode, render: (f) => (f.sourceCode ? <span className="mono">{f.sourceCode}</span> : <span className="muted">–</span>) },
  { key: 'rows', header: 'Wiersze', align: 'right', sortValue: (f) => f.rows, render: (f) => formatNumber(f.rows) },
  { key: 'size', header: 'Rozmiar', align: 'right', sortValue: (f) => f.size, render: (f) => formatSize(f.size) },
  { key: 'modifiedAt', header: 'Zmodyfikowano', sortValue: (f) => new Date(f.modifiedAt), render: (f) => formatDateTime(f.modifiedAt) },
  { key: 'description', header: 'Opis', sortValue: (f) => f.description, wrap: true, render: (f) => <span className="muted">{f.description}</span> },
];

const tiles: Array<{ key: string; label: string; decision: string | null; tone?: 'error' | 'warning' }> = [
  { key: 'files', label: 'Pliki', decision: null },
  { key: 'imported', label: 'Zaimportowane', decision: Decisions.imported },
  { key: 'skipped', label: 'Pominięte', decision: Decisions.skipped },
  { key: 'duplicates', label: 'Duplikaty', decision: Decisions.duplicate },
  { key: 'unrecognized', label: 'Nierozpoznane', decision: Decisions.unrecognized, tone: 'warning' },
  { key: 'errors', label: 'Błędy', decision: Decisions.error, tone: 'error' },
];

/** Szczegóły importu: podsumowanie (kafelki filtrują pliki), kto i kiedy, problemy, pliki z decyzjami; poprzedni / następny import. */
export function BatchDetailView({ batchId, version }: { batchId: number; version: number }) {
  const details = useBridgeQuery('Import.GetBatchDetails', { batchId });
  const history = useBridgeQuery('Import.GetHistory', { count: 500 });
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({});
  const [sort, setSort] = useState<SortState>(null);

  const seen = useRef(version);
  useEffect(() => {
    if (seen.current === version) return;
    seen.current = version;
    details.reload();
  }, [version, details]);
  useEffect(() => {
    setQuery('');
    setFilters({});
  }, [batchId]);

  const files = details.data?.files ?? [];
  const searched = useMemo(() => searchRows(files, query, (f) => [f.fileName, f.location, f.sourceCode, f.description]), [files, query]);
  const filtered = useMemo(() => filterRows(searched, filters, (f, k) => (k === 'decision' ? f.decision : f.location)), [searched, filters]);
  // Domyślnie: błędy i nierozpoznane najpierw.
  const rank = [Decisions.error, Decisions.unrecognized, Decisions.imported, Decisions.duplicate, Decisions.skipped] as string[];
  const sorted = useMemo(
    () => (sort ? sortRows(filtered, columns.find((c) => c.key === sort.key)?.sortValue, sort.direction) : [...filtered].sort((a, b) => rank.indexOf(a.decision) - rank.indexOf(b.decision))),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [filtered, sort],
  );
  const decisions = countBy(searched, (f) => f.decision);
  const locations = countBy(searched, (f) => f.location);

  const ids = (history.data ?? []).map((b) => b.id);
  const index = ids.indexOf(batchId);
  const newer = index > 0 ? ids[index - 1] : undefined;
  const older = index >= 0 && index < ids.length - 1 ? ids[index + 1] : undefined;

  const batch = details.data?.batch;
  const kind = batch ? batchKind(batch.status) : null;
  const activeDecision = filters.decision?.length === 1 ? filters.decision[0] : null;

  return (
    <div className="import-detail">
      <PageHeader
        back={{ to: '/import/history', label: 'Historia importów' }}
        title={`Import #${batchId}`}
        status={kind && <StatusBadge {...batchView[kind]} title={batch?.status} />}
        subtitle={batch ? `${formatDateTime(batch.startedAt)} · ${batch.user}` : undefined}
        actions={
          <>
            <Button icon="back" disabled={older === undefined} onClick={() => older && navigate(`/import/history/${older}`)}>
              Starszy
            </Button>
            <Button disabled={newer === undefined} onClick={() => newer && navigate(`/import/history/${newer}`)}>
              Nowszy
            </Button>
          </>
        }
      />
      {details.error && <Alert tone="error" title="Nie udało się odczytać importu">{details.error.message}</Alert>}
      {details.loading && !details.data && <LoadingIndicator label="Wczytywanie importu…" />}
      {details.data && !batch && <EmptyState icon="alert" title={`Nie ma importu #${batchId}`} description="Import nie istnieje albo jest starszy niż 500 ostatnich importów." />}
      {batch && (
        <div className="ui-stack">
          <div className="import-tiles">
            {tiles.map((tile) => {
              const value = batch[tile.key as keyof typeof batch] as number;
              const pressed = tile.decision ? activeDecision === tile.decision : activeDecision === null && !filters.decision?.length;
              return (
                <button
                  key={tile.key}
                  type="button"
                  className={`ui-card import-tile${tile.tone && value > 0 ? ` import-tile--${tile.tone}` : ''}`}
                  aria-pressed={pressed}
                  onClick={() => setFilters((f) => ({ ...f, decision: tile.decision && !pressed ? [tile.decision] : [] }))}
                  title={tile.decision ? `Pokaż pliki: ${tile.label.toLowerCase()}` : 'Pokaż wszystkie pliki'}
                >
                  <span className="import-tile__value">{value}</span>
                  <span className="import-tile__label">{tile.label}</span>
                </button>
              );
            })}
          </div>

          <section className="ui-card ui-card__body">
            <Fields
              fields={[
                { label: 'Rozpoczęty', value: formatDateTime(batch.startedAt) },
                { label: 'Zakończony', value: batch.finishedAt ? formatDateTime(batch.finishedAt) : 'w toku' },
                { label: 'Czas trwania', value: formatDuration(durationSeconds(batch.startedAt, batch.finishedAt)) },
                { label: 'Kto', value: batch.user },
                { label: 'Komputer', value: batch.machine },
                { label: 'Wersja aplikacji', value: batch.appVersion },
                { label: 'Status (zapis w bazie)', value: batch.status },
              ]}
            />
          </section>

          {details.data!.problems.length > 0 && (
            <section className="ui-card ui-card__body">
              <h2>Otwarte problemy importu</h2>
              <ul className="import-issues">
                {details.data!.problems.map((p, i) => (
                  <li key={i}>
                    <StatusBadge tone={p.level === 'error' ? 'error' : 'warning'} label={p.level === 'error' ? 'Błąd' : 'Ostrzeżenie'} />
                    {p.element && <span className="mono">{p.element}</span>} {p.message}
                  </li>
                ))}
              </ul>
            </section>
          )}

          <section>
            <h2 className="ui-section-title">Pliki importu</h2>
            <div className="ui-toolbar">
              <SearchInput value={query} onChange={setQuery} placeholder="Szukaj: plik, lokalizacja, źródło, opis" />
            </div>
            <div className="ui-toolbar">
              <FilterPanel
                value={filters}
                onChange={setFilters}
                groups={[
                  { key: 'decision', label: 'Decyzja', options: Object.keys(decisions).map((d) => ({ value: d, label: decision(d).label, count: decisions[d] })) },
                  { key: 'location', label: 'Lokalizacja', options: Object.keys(locations).map((l) => ({ value: l, label: l, count: locations[l] })) },
                ]}
              />
            </div>
            <DataTable
              label={`Pliki importu #${batchId}`}
              columns={columns}
              rows={sorted}
              rowKey={(f) => f.id}
              sort={sort}
              onSortChange={setSort}
              empty={<EmptyState title={files.length === 0 ? 'Import nie objął żadnego pliku' : 'Żaden plik nie spełnia warunków'} />}
            />
          </section>
        </div>
      )}
    </div>
  );
}
