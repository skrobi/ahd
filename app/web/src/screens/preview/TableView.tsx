import { useMemo, useState } from 'react';
import type { PreviewRow, PreviewStatus } from '../../bridge/contracts/preview';
import { useBridgeQuery } from '../../bridge/hooks';
import {
  Alert,
  Button,
  DataTable,
  DetailPanel,
  EmptyState,
  Fields,
  FilterPanel,
  LoadingIndicator,
  Pagination,
  SearchInput,
  StatusBadge,
  type Column,
  type FilterValue,
  type Tone,
} from '../../ui/components';
import { formatDateTime, formatNumber } from '../../ui/format';
import { countBy, filterRows, paginate, searchRows, sortRows, type SortState } from '../../ui/table';

export const statusView: Record<PreviewStatus, { tone: Tone; label: string }> = {
  ok: { tone: 'ok', label: 'Zakończony' },
  warning: { tone: 'warning', label: 'Ostrzeżenia' },
  error: { tone: 'error', label: 'Błąd' },
  running: { tone: 'running', label: 'Trwa' },
};

const columns: Column<PreviewRow>[] = [
  { key: 'name', header: 'Nazwa', sortValue: (r) => r.name },
  { key: 'source', header: 'Źródło', sortValue: (r) => r.source, render: (r) => <span className="mono">{r.source}</span> },
  { key: 'status', header: 'Status', sortValue: (r) => statusView[r.status].label, render: (r) => <StatusBadge {...statusView[r.status]} /> },
  { key: 'rows', header: 'Wiersze', align: 'right', sortValue: (r) => r.rows, render: (r) => formatNumber(r.rows) },
  { key: 'startedAt', header: 'Rozpoczęty', sortValue: (r) => new Date(r.startedAt), render: (r) => formatDateTime(r.startedAt) },
  { key: 'user', header: 'Użytkownik', sortValue: (r) => r.user },
];

const PAGE_SIZE = 15;

/** Lista z wyszukiwaniem, filtrami, sortowaniem, stronami i panelem szczegółów – wzór list kolejnych ekranów. */
export function TableView() {
  const { data, loading, error, reload } = useBridgeQuery('Preview.GetRows');
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({});
  const [sort, setSort] = useState<SortState>({ key: 'startedAt', direction: 'desc' });
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<PreviewRow | null>(null);

  const rows = data ?? [];
  const searched = useMemo(() => searchRows(rows, query, (r) => [r.name, r.source, r.user]), [rows, query]);
  const filtered = useMemo(
    () => filterRows(searched, filters, (r, key) => (key === 'status' ? r.status : r.source)),
    [searched, filters],
  );
  const sorted = useMemo(() => sortRows(filtered, columns.find((c) => c.key === sort?.key)?.sortValue, sort?.direction ?? 'asc'), [filtered, sort]);
  const current = paginate(sorted, page, PAGE_SIZE);
  const statusCounts = countBy(searched, (r) => r.status);
  const sourceCounts = countBy(searched, (r) => r.source);

  const update = <T,>(setter: (value: T) => void) => (value: T) => {
    setter(value);
    setPage(1);
  };

  return (
    <section style={{ display: 'flex', gap: 16, flex: 1, minHeight: 0 }}>
        <div style={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
          <div className="ui-toolbar">
            <SearchInput value={query} onChange={update(setQuery)} placeholder="Szukaj: nazwa, źródło, użytkownik  ( / )" shortcut />
            <Button icon="refresh" onClick={reload} busy={loading}>
              Odśwież
            </Button>
          </div>
          <div className="ui-toolbar">
            <FilterPanel
              value={filters}
              onChange={update(setFilters)}
              groups={[
                { key: 'status', label: 'Status', options: (Object.keys(statusView) as PreviewStatus[]).map((s) => ({ value: s, label: statusView[s].label, count: statusCounts[s] ?? 0 })) },
                { key: 'source', label: 'Źródło', options: Object.keys(sourceCounts).sort().map((s) => ({ value: s, label: s, count: sourceCounts[s] })) },
              ]}
            />
          </div>
          {error && <Alert tone="error" title="Nie udało się pobrać danych">{error.message}</Alert>}
          {loading && !data ? (
            <LoadingIndicator />
          ) : (
            <DataTable
              label="Przykładowe importy"
              columns={columns}
              rows={current.rows}
              rowKey={(r) => r.id}
              sort={sort}
              onSortChange={update(setSort)}
              selectedKey={selected?.id}
              onRowClick={setSelected}
              empty={
                <EmptyState
                  title="Brak wierszy spełniających warunki"
                  description="Zmień wyszukiwanie albo wyczyść filtry."
                  action={<Button onClick={() => { setQuery(''); setFilters({}); }}>Wyczyść</Button>}
                />
              }
            />
          )}
          <Pagination {...current} onPage={setPage} />
        </div>
        {selected && (
          <div style={{ width: 320, flex: 'none' }}>
            <DetailPanel
              title={selected.name}
              subtitle={`#${selected.id}`}
              status={<StatusBadge {...statusView[selected.status]} />}
              onClose={() => setSelected(null)}
            >
              <Fields
                fields={[
                  { label: 'Źródło', value: <span className="mono">{selected.source}</span> },
                  { label: 'Wiersze', value: formatNumber(selected.rows) },
                  { label: 'Rozpoczęty', value: formatDateTime(selected.startedAt) },
                  { label: 'Użytkownik', value: selected.user },
                ]}
              />
            </DetailPanel>
          </div>
        )}
      </section>

  );
}
