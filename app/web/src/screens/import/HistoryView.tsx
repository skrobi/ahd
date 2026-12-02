import { useEffect, useMemo, useRef, useState } from 'react';
import type { ImportBatch } from '../../bridge/contracts/import';
import { useBridgeQuery } from '../../bridge/hooks';
import { navigate } from '../../router/router';
import { Alert, Button, DataTable, EmptyState, FilterPanel, LoadingIndicator, PageHeader, Pagination, SearchInput, StatusBadge, type Column, type FilterValue } from '../../ui/components';
import { formatDateTime, formatDuration } from '../../ui/format';
import { countBy, filterRows, paginate, searchRows, sortRows, type SortState } from '../../ui/table';
import { batchKind, batchView, durationSeconds, type BatchKind } from './importStatus';

const count = (value: number, tone?: 'error' | 'warning') =>
  value === 0 ? <span className="muted">0</span> : <span className={tone ? `import-count import-count--${tone}` : undefined}>{value}</span>;

const columns: Column<ImportBatch>[] = [
  { key: 'id', header: 'Import', sortValue: (b) => b.id, render: (b) => <strong>#{b.id}</strong> },
  { key: 'status', header: 'Status', sortValue: (b) => batchView[batchKind(b.status)].label, render: (b) => <StatusBadge {...batchView[batchKind(b.status)]} title={b.status} /> },
  { key: 'startedAt', header: 'Rozpoczęty', sortValue: (b) => new Date(b.startedAt), render: (b) => formatDateTime(b.startedAt) },
  { key: 'duration', header: 'Czas', align: 'right', sortValue: (b) => durationSeconds(b.startedAt, b.finishedAt), render: (b) => formatDuration(durationSeconds(b.startedAt, b.finishedAt)) },
  {
    key: 'user',
    header: 'Kto',
    sortValue: (b) => b.user,
    render: (b) => (
      <div className="import-who">
        <span>{b.user}</span>
        <span className="muted">{b.machine}</span>
      </div>
    ),
  },
  { key: 'files', header: 'Pliki', align: 'right', sortValue: (b) => b.files },
  { key: 'imported', header: 'Zaimp.', align: 'right', sortValue: (b) => b.imported, render: (b) => count(b.imported) },
  { key: 'skipped', header: 'Pomin.', align: 'right', sortValue: (b) => b.skipped, render: (b) => count(b.skipped) },
  { key: 'duplicates', header: 'Dupl.', align: 'right', sortValue: (b) => b.duplicates, render: (b) => count(b.duplicates) },
  { key: 'unrecognized', header: 'Nierozp.', align: 'right', sortValue: (b) => b.unrecognized, render: (b) => count(b.unrecognized, 'warning') },
  { key: 'errors', header: 'Błędy', align: 'right', sortValue: (b) => b.errors, render: (b) => count(b.errors, 'error') },
];

const PAGE_SIZE = 25;

/** Historia importów: wszyscy użytkownicy, wyszukiwanie, filtr statusu, sortowanie, strony; wiersz → szczegóły. */
export function HistoryView({ version }: { version: number }) {
  const history = useBridgeQuery('Import.GetHistory', { count: 500 });
  // Po zakończonym imporcie (version) – ponowny odczyt.
  const seen = useRef(version);
  useEffect(() => {
    if (seen.current === version) return;
    seen.current = version;
    history.reload();
  }, [version, history]);
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({});
  const [sort, setSort] = useState<SortState>({ key: 'id', direction: 'desc' });
  const [page, setPage] = useState(1);

  const rows = history.data ?? [];
  const searched = useMemo(() => searchRows(rows, query, (b) => [`#${b.id}`, b.user, b.machine, b.status, b.appVersion]), [rows, query]);
  const filtered = useMemo(() => filterRows(searched, filters, (b) => batchKind(b.status)), [searched, filters]);
  const sorted = useMemo(() => sortRows(filtered, columns.find((c) => c.key === sort?.key)?.sortValue, sort?.direction ?? 'desc'), [filtered, sort]);
  const current = paginate(sorted, page, PAGE_SIZE);
  const kinds = countBy(searched, (b) => batchKind(b.status));
  const update = <T,>(setter: (value: T) => void) => (value: T) => {
    setter(value);
    setPage(1);
  };

  return (
    <div className="import-history">
      <PageHeader
        title="Historia importów"
        subtitle="Wszystkie importy – kto, kiedy, z jakim wynikiem. Kliknij import, aby zobaczyć pliki i problemy."
        actions={
          <Button icon="refresh" onClick={history.reload} busy={history.loading}>
            Odśwież
          </Button>
        }
      />
      {history.error && <Alert tone="error" title="Nie udało się odczytać historii">{history.error.message}</Alert>}
      <div className="ui-toolbar">
        <SearchInput value={query} onChange={update(setQuery)} placeholder="Szukaj: numer, użytkownik, komputer, wersja" shortcut />
        <FilterPanel
          value={filters}
          onChange={update(setFilters)}
          groups={[{ key: 'kind', label: 'Status', options: (Object.keys(batchView) as BatchKind[]).filter((k) => kinds[k]).map((k) => ({ value: k, label: batchView[k].label, count: kinds[k] })) }]}
        />
      </div>
      {history.loading && !history.data ? (
        <LoadingIndicator label="Wczytywanie historii…" />
      ) : (
        <DataTable
          label="Historia importów"
          columns={columns}
          rows={current.rows}
          rowKey={(b) => b.id}
          sort={sort}
          onSortChange={update(setSort)}
          onRowClick={(b) => navigate(`/import/history/${b.id}`)}
          empty={<EmptyState icon="history" title={rows.length === 0 ? 'Brak importów w bazie' : 'Żaden import nie spełnia warunków'} />}
        />
      )}
      <Pagination {...current} onPage={setPage} />
    </div>
  );
}
