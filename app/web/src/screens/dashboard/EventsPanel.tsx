import { useMemo, useState } from 'react';
import type { DashboardEvent } from '../../bridge/contracts/dashboard';
import { Button, EmptyState, FilterPanel, Pagination, SearchInput, type FilterValue } from '../../ui/components';
import { countBy, filterRows, paginate, searchRows } from '../../ui/table';
import { DashboardPanel } from './DashboardPanel';
import { groupByDay } from './dashboard';

const PAGE_SIZE = 20;
/** Ile obszarów pokazać jako filtry (najczęstsze); pozostałe – przez wyszukiwanie. */
const AREA_FILTERS = 6;

/** „Ostatnie zdarzenia” – dziennik (do 60 wpisów) w grupach dni, pełna treść wpisu, filtr obszaru i wyszukiwanie. */
export function EventsPanel({ events, collapsed, onToggle }: { events: DashboardEvent[]; collapsed: boolean; onToggle: () => void }) {
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({});
  const [page, setPage] = useState(1);

  const searched = useMemo(() => searchRows(events, query, (e) => [e.message, e.where, e.who]), [events, query]);
  const visible = useMemo(() => filterRows(searched, filters, (e) => e.where), [searched, filters]);
  const areas = Object.entries(countBy(searched, (e) => e.where))
    .sort((a, b) => b[1] - a[1])
    .slice(0, AREA_FILTERS);
  const current = paginate(visible, page, PAGE_SIZE);
  const groups = groupByDay(current.rows, new Date());

  return (
    <DashboardPanel
      id="events"
      title="Ostatnie zdarzenia"
      collapsed={collapsed}
      onToggle={onToggle}
      badges={<span className="dashboard-panel__count">{events.length}</span>}
      note={<span className="muted">najnowsze wpisy dziennika</span>}
    >
      {events.length > 0 && (
        <div className="dashboard-panel__tools">
          <SearchInput value={query} onChange={(v) => { setQuery(v); setPage(1); }} placeholder="Szukaj: treść, obszar, użytkownik" label="Szukaj w zdarzeniach" />
          <FilterPanel
            value={filters}
            onChange={(v) => { setFilters(v); setPage(1); }}
            groups={[{ key: 'where', label: 'Obszar', options: areas.map(([area, count]) => ({ value: area, label: area, count })) }]}
          />
        </div>
      )}
      <div className="dashboard-panel__list">
        {events.length === 0 ? (
          <EmptyState icon="history" title="Brak wpisów w dzienniku" />
        ) : visible.length === 0 ? (
          <EmptyState title="Żaden wpis nie spełnia warunków" action={<Button onClick={() => { setQuery(''); setFilters({}); }}>Wyczyść filtry</Button>} />
        ) : (
          groups.map((group) => (
            <div key={group.key} className="event-day">
              <h3 className="event-day__label">{group.label}</h3>
              <ul className="event-list">
                {group.items.map((event, index) => (
                  <li key={`${event.at}-${index}`} className="event">
                    <span className="event__time mono">{new Date(event.at).toLocaleTimeString('pl-PL', { hour: '2-digit', minute: '2-digit' })}</span>
                    <div className="event__body">
                      <div className="event__meta">
                        <span className="event__where">{event.where}</span>
                        <span className="muted">{event.who}</span>
                      </div>
                      <div className="event__message">{event.message}</div>
                    </div>
                  </li>
                ))}
              </ul>
            </div>
          ))
        )}
      </div>
      {visible.length > PAGE_SIZE && (
        <div className="dashboard-panel__footer">
          <Pagination {...current} onPage={setPage} />
        </div>
      )}
    </DashboardPanel>
  );
}
