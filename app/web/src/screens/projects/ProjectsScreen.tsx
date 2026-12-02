import { useMemo, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { ProjectListEntry } from '../../bridge/contracts/projects';
import { useBridgeEvent, useBridgeQuery } from '../../bridge/hooks';
import { BridgeError } from '../../bridge/types';
import {
  Alert,
  Button,
  DataTable,
  EmptyState,
  FilterPanel,
  LoadingIndicator,
  Modal,
  PageHeader,
  SearchInput,
  StatusBadge,
  useNotify,
  type Column,
  type FilterValue,
} from '../../ui/components';
import { formatDateTime } from '../../ui/format';
import { countBy, filterRows, searchRows, sortRows, type SortState } from '../../ui/table';
import { plural } from '../dashboard/dashboard';
import { attentionRank, runName, runState, runStateView, type RunState } from './projects';
import './projects.css';

/**
 * Programy – lista (ekran webowy modułu Projects). „Otwórz” i „Nowy program” – dotychczasowe ekrany WPF (program, kreator)
 * w tym samym miejscu; po powrocie lista odświeża się (Screen.Activated). Zakończony przebieg – Projects.RunFinished.
 */
export function ProjectsScreen() {
  const list = useBridgeQuery('Projects.GetList');
  useBridgeEvent('Screen.Activated', list.reload);
  useBridgeEvent('Projects.RunFinished', list.reload);
  const { notify, notifyError } = useNotify();
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<FilterValue>({});
  const [sort, setSort] = useState<SortState>(null);
  const [opening, setOpening] = useState<string | null>(null);
  const [toDelete, setToDelete] = useState<ProjectListEntry | null>(null);

  const open = async (code: string) => {
    setOpening(code);
    try {
      await bridge().call('Projects.Open', { code });
    } catch (error) {
      notifyError(`Nie udało się otworzyć programu ${code}`, error);
    } finally {
      setOpening(null);
    }
  };
  const create = () => bridge().call('Projects.New').catch((error) => notifyError('Nie udało się otworzyć kreatora', error));

  const columns: Column<ProjectListEntry>[] = [
    { key: 'code', header: 'Kod', sortValue: (p) => p.code, render: (p) => <strong className="project-code">{p.code}</strong> },
    { key: 'name', header: 'Nazwa', sortValue: (p) => p.name, wrap: true },
    { key: 'type', header: 'Typ', sortValue: (p) => p.typeLabel, render: (p) => <span className={`project-type project-type--${p.type.toLowerCase()}`}>{p.typeLabel}</span> },
    {
      key: 'state',
      header: 'Ostatni przebieg',
      sortValue: (p) => attentionRank[runState(p.lastRun)],
      render: (p) => {
        const state = runState(p.lastRun);
        return (
          <div className="project-run" title={p.lastRun?.summary ?? undefined}>
            <StatusBadge {...runStateView[state]} />
            {p.lastRun && (
              <span className="muted">
                {runName(p.lastRun)} · {formatDateTime(p.lastRun.finishedAt ?? p.lastRun.startedAt)}
              </span>
            )}
          </div>
        );
      },
    },
    {
      key: 'problems',
      header: 'Problemy',
      sortValue: (p) => (p.lastRun ? p.lastRun.errors * 1000 + p.lastRun.warnings : -1),
      render: (p) =>
        !p.lastRun || p.lastRun.running ? (
          <span className="muted">–</span>
        ) : (
          <span className="project-problems">
            <span className={p.lastRun.errors > 0 ? 'is-error' : 'muted'}>{plural(p.lastRun.errors, 'błąd', 'błędy', 'błędów')}</span>
            <span className={p.lastRun.warnings > 0 ? 'is-warning' : 'muted'}>{plural(p.lastRun.warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')}</span>
          </span>
        ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (p) => (
        <div className="project-actions" onClick={(e) => e.stopPropagation()}>
          <Button size="sm" variant="primary" onClick={() => open(p.code)} busy={opening === p.code}>
            Otwórz
          </Button>
          <Button size="sm" variant="ghost" icon="x" aria-label={`Usuń program ${p.code}`} title="Usuń program" onClick={() => setToDelete(p)} />
        </div>
      ),
    },
  ];

  const rows = list.data ?? [];
  const searched = useMemo(() => searchRows(rows, query, (p) => [p.code, p.name, p.typeLabel, p.lastRun?.label]), [rows, query]);
  const filtered = useMemo(() => filterRows(searched, filters, (p, k) => (k === 'type' ? p.typeLabel : runState(p.lastRun))), [searched, filters]);
  const sorted = useMemo(
    () =>
      sort
        ? sortRows(filtered, columns.find((c) => c.key === sort.key)?.sortValue, sort.direction)
        : [...filtered].sort((a, b) => attentionRank[runState(a.lastRun)] - attentionRank[runState(b.lastRun)] || a.code.localeCompare(b.code, 'pl')),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [filtered, sort],
  );
  const types = countBy(searched, (p) => p.typeLabel);
  const states = countBy(searched, (p) => runState(p.lastRun));
  const attention = rows.filter((p) => ['error', 'action'].includes(runState(p.lastRun))).length;

  const deleted = (code: string) => {
    setToDelete(null);
    notify({ tone: 'ok', title: `Program ${code} usunięty`, message: 'Folder programu na dysku i dane importów RABIT zostały.' });
    list.reload();
  };

  return (
    <div className="ui-page projects">
      <PageHeader
        title="Programy"
        subtitle={
          list.data
            ? `${rows.length} programów${attention > 0 ? ` · ${attention} wymaga uwagi (błędy albo akcja w przebiegu)` : ''}. Kliknij program, aby otworzyć strukturę, wskaźniki i przebieg.`
            : undefined
        }
        actions={
          <>
            <Button icon="refresh" onClick={list.reload} busy={list.loading && !!list.data}>
              Odśwież
            </Button>
            <Button variant="primary" icon="sparkle" onClick={create}>
              Nowy program
            </Button>
          </>
        }
      />
      {list.error && (
        <Alert tone="error" title="Nie udało się wczytać programów" action={<Button onClick={list.reload}>Ponów</Button>}>
          {list.error.message}
        </Alert>
      )}
      {!list.data && list.loading && <LoadingIndicator label="Wczytywanie programów…" />}
      {list.data && (
        <>
          <div className="ui-toolbar">
            <SearchInput value={query} onChange={setQuery} placeholder="Szukaj: kod, nazwa, typ, przebieg" shortcut />
          </div>
          <div className="ui-toolbar">
            <FilterPanel
              value={filters}
              onChange={setFilters}
              groups={[
                { key: 'state', label: 'Przebieg', options: (Object.keys(runStateView) as RunState[]).filter((s) => states[s]).map((s) => ({ value: s, label: runStateView[s].label, count: states[s] })) },
                { key: 'type', label: 'Typ', options: Object.keys(types).sort().map((t) => ({ value: t, label: t, count: types[t] })) },
              ]}
            />
          </div>
          <DataTable
            label="Programy"
            columns={columns}
            rows={sorted}
            rowKey={(p) => p.code}
            sort={sort}
            onSortChange={setSort}
            onRowClick={(p) => open(p.code)}
            empty={
              rows.length === 0 ? (
                <EmptyState icon="folder" title="Brak programów" description="Utwórz pierwszy program kreatorem." action={<Button variant="primary" onClick={create}>Nowy program</Button>} />
              ) : (
                <EmptyState title="Żaden program nie spełnia warunków" action={<Button onClick={() => { setQuery(''); setFilters({}); }}>Wyczyść filtry</Button>} />
              )
            }
          />
        </>
      )}
      <DeleteDialog project={toDelete} onClose={() => setToDelete(null)} onDeleted={deleted} />
    </div>
  );
}

/** Trwałe usunięcie programu – potwierdzenie wpisaniem kodu (operacji nie można cofnąć). */
function DeleteDialog({ project, onClose, onDeleted }: { project: ProjectListEntry | null; onClose: () => void; onDeleted: (code: string) => void }) {
  const [typed, setTyped] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const close = () => {
    if (busy) return;
    setTyped('');
    setError(null);
    onClose();
  };
  const confirm = async () => {
    if (!project) return;
    setBusy(true);
    setError(null);
    try {
      await bridge().call('Projects.Delete', { code: project.code });
      setTyped('');
      onDeleted(project.code);
    } catch (e) {
      setError(e instanceof BridgeError ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <Modal
      open={project !== null}
      title={`Usunąć program ${project?.code ?? ''}?`}
      onClose={close}
      footer={
        <>
          <Button onClick={close} disabled={busy}>
            Anuluj
          </Button>
          <Button variant="danger" icon="x" onClick={confirm} busy={busy} disabled={typed.trim() !== project?.code}>
            Usuń trwale
          </Button>
        </>
      }
    >
      {project && (
        <div className="ui-stack" style={{ gap: 12 }}>
          <p style={{ margin: 0 }}>
            <strong>{project.code}</strong> – {project.name} zostanie trwale usunięty ze <strong>wszystkimi danymi</strong>: nakładka Performance
            Objectives, słowniki programu z historią, Cost Category programu, przebiegi z wynikami i zatwierdzeniami.
          </p>
          <p className="muted" style={{ margin: 0 }}>
            Operacji nie można cofnąć. Folder programu na dysku i dane importów RABIT zostają.
          </p>
          <label className="ui-stack" style={{ gap: 4 }}>
            <span>
              Wpisz kod programu <strong className="mono">{project.code}</strong>, aby potwierdzić:
            </span>
            <input className="ui-input" value={typed} onChange={(e) => setTyped(e.target.value)} autoComplete="off" spellCheck={false} />
          </label>
          {error && <Alert tone="error" title="Program nie został usunięty">{error}</Alert>}
        </div>
      )}
    </Modal>
  );
}
