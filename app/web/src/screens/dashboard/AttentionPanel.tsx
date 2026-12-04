import { useMemo, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { DashboardProblem } from '../../bridge/contracts/dashboard';
import { Button, EmptyState, FilterPanel, Modal, SearchInput, StatusBadge, useNotify, type FilterValue } from '../../ui/components';
import { DashboardPanel } from './DashboardPanel';
import { countBy, filterRows, searchRows } from '../../ui/table';
import { badgeTone, plural, whenLabel } from './dashboard';

/**
 * „Wymaga uwagi” – otwarte problemy (błędy najpierw, jak w C#). Filtry: poziom i źródło; wyszukiwanie w treści.
 * „Rozwiązane” – po potwierdzeniu (zamknięcie problemu z wpisem w dzienniku).
 */
type Props = { problems: DashboardProblem[]; onChanged: () => void; collapsed: boolean; onToggle: () => void };

export function AttentionPanel({ problems, onChanged, collapsed, onToggle }: Props) {
  const { notify, notifyError } = useNotify();
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({});
  const [confirm, setConfirm] = useState<DashboardProblem | null>(null);
  const [resolving, setResolving] = useState(false);

  const searched = useMemo(() => searchRows(problems, query, (p) => [p.text, p.source]), [problems, query]);
  const visible = useMemo(() => filterRows(searched, filters, (p, key) => (key === 'level' ? p.level : p.source)), [searched, filters]);
  const levels = countBy(searched, (p) => p.level);
  const sources = countBy(searched, (p) => p.source);
  const errors = problems.filter((p) => p.level === 'error').length;
  const warnings = problems.length - errors;
  const now = new Date();

  const resolve = async () => {
    if (!confirm) return;
    setResolving(true);
    try {
      await bridge().call('Dashboard.ResolveProblem', { problemId: confirm.problemId });
      notify({ tone: 'ok', title: `Problem #${confirm.problemId} oznaczony jako rozwiązany`, message: 'Wpis zapisano w dzienniku.' });
      setConfirm(null);
      onChanged();
    } catch (error) {
      notifyError('Nie udało się oznaczyć problemu jako rozwiązanego', error);
    } finally {
      setResolving(false);
    }
  };

  return (
    <DashboardPanel
      id="attention"
      title="Wymaga uwagi"
      collapsed={collapsed}
      onToggle={onToggle}
      grow={1.15}
      badges={
        <>
          {errors > 0 && <StatusBadge tone="error" label={plural(errors, 'błąd', 'błędy', 'błędów')} />}
          {warnings > 0 && <StatusBadge tone="warning" label={plural(warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')} />}
          {problems.length === 0 && <StatusBadge tone="ok" label="brak problemów" />}
        </>
      }
    >
      {problems.length > 0 && (
        <div className="dashboard-panel__tools">
          <SearchInput value={query} onChange={setQuery} placeholder="Szukaj w problemach" label="Szukaj w problemach" />
          <FilterPanel
            value={filters}
            onChange={setFilters}
            groups={[
              {
                key: 'level',
                label: 'Poziom',
                options: [
                  { value: 'error', label: 'Błędy', count: levels.error ?? 0 },
                  { value: 'warning', label: 'Ostrzeżenia', count: levels.warning ?? 0 },
                ],
              },
              { key: 'source', label: 'Źródło', options: Object.keys(sources).sort().map((s) => ({ value: s, label: s, count: sources[s] })) },
            ]}
          />
        </div>
      )}
      <div className="dashboard-panel__list">
        {problems.length === 0 ? (
          <EmptyState icon="check" title="Brak otwartych problemów" description="Import, słowniki i przebiegi nie zgłaszają błędów ani ostrzeżeń." />
        ) : visible.length === 0 ? (
          <EmptyState
            title="Żaden problem nie spełnia warunków"
            action={<Button onClick={() => { setQuery(''); setFilters({}); }}>Wyczyść filtry</Button>}
          />
        ) : (
          <ul className="problem-list">
            {visible.map((problem) => (
              <li key={problem.problemId} className={`problem problem--${problem.level}`}>
                <div className="problem__meta">
                  <StatusBadge tone={badgeTone(problem.level)} label={problem.level === 'error' ? 'Błąd' : 'Ostrzeżenie'} />
                  <span className="problem__source">{problem.source}</span>
                  <span className="problem__when" title={new Date(problem.at).toLocaleString('pl-PL')}>
                    {whenLabel(problem.at, now)}
                  </span>
                </div>
                <p className="problem__text">{problem.text}</p>
                <Button size="sm" icon="check" onClick={() => setConfirm(problem)} className="problem__resolve">
                  Rozwiązane
                </Button>
              </li>
            ))}
          </ul>
        )}
      </div>

      <Modal
        open={confirm !== null}
        title="Oznaczyć problem jako rozwiązany?"
        onClose={() => !resolving && setConfirm(null)}
        footer={
          <>
            <Button onClick={() => setConfirm(null)} disabled={resolving}>
              Anuluj
            </Button>
            <Button variant="primary" icon="check" onClick={resolve} busy={resolving}>
              Rozwiązane
            </Button>
          </>
        }
      >
        {confirm && (
          <>
            <p style={{ marginTop: 0 }}>
              <strong>#{confirm.problemId} · {confirm.source}</strong>
              <br />
              {confirm.text}
            </p>
            <p className="muted" style={{ marginBottom: 0 }}>
              Problem zniknie z listy, a w dzienniku powstanie wpis z Twoim kontem. Jeśli przyczyna nadal istnieje, kolejna kontrola zgłosi go ponownie.
            </p>
          </>
        )}
      </Modal>
    </DashboardPanel>
  );
}
