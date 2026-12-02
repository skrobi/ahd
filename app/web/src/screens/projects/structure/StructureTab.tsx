import type { ExpandedState } from '@tanstack/react-table';
import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { ObjectivesIssue } from '../../../bridge/contracts/objectives';
import type { StructureView } from '../../../bridge/contracts/structure';
import { useUserSetting } from '../../../settings/userSettings';
import { Alert, Button, LoadingIndicator, Modal, SearchInput, StatusBadge, useNotify } from '../../../ui/components';
import { plural } from '../../dashboard/dashboard';
import { addNode, canMove, children, dropTarget, group, localIssues, moveNodes, newKey, outdent, removeNodes, shift, updateNode, virtualNode } from '../objectives/tree';
import { useObjectivesDraft } from '../objectives/useObjectivesDraft';
import { ElementDialog, MoveDialog } from './dialogs';
import { composeRows } from './model';
import { cellKey, StructureGrid, type CellChange, type CellState } from './StructureGrid';
import './structure.css';

/** Wpis historii cofania: zmiana drzewa (cofa wersja robocza) albo komórki zapisane w bazie (cofnięcie zapisuje poprzednie wartości). */
type Action = { kind: 'tree' } | { kind: 'cells'; changes: CellChange[] };

const expandedByCode = new Map<string, ExpandedState>();
const SAVE_DELAY = 250;

/**
 * Zakładka Struktura ekranu programu: jedna tabela – nakładka Performance Objectives z rozwinięciem P1S i kolumnami WP, CAM,
 * Cost Category, Baseline, Schedule, Operational EV, Materials, Financial EV. Komórki (WP, CAM, budżet, daty…) zapisują się od
 * razu; zmiany drzewa (przeciąganie, kolejność, grupy, węzły wirtualne, nazwa i P1S węzła) – „Zapisz strukturę”.
 */
export function StructureTab({ code, onClassic }: { code: string; onClassic: () => void }) {
  const draft = useObjectivesDraft(code);
  const { notify, notifyError } = useNotify();
  const [view, setView] = useState<StructureView | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState('');
  const [selection, setSelection] = useState<number[]>([]);
  const [cellStates, setCellStates] = useState<Map<string, CellState>>(new Map());
  const [notice, setNotice] = useState('');
  const [issues, setIssues] = useState<ObjectivesIssue[]>([]);
  const [saving, setSaving] = useState(false);
  const [conflict, setConflict] = useState<string | null>(null);
  const [moveOpen, setMoveOpen] = useState(false);
  const [elementOpen, setElementOpen] = useState(false);
  const [discardOpen, setDiscardOpen] = useState(false);
  const [confirmWp, setConfirmWp] = useState<CellChange[] | null>(null);
  const [history, setHistory] = useState<Action[]>([]);
  const [future, setFuture] = useState<Action[]>([]);
  const [expanded, setExpandedState] = useState<ExpandedState>(() => expandedByCode.get(code) ?? {});
  const [collapsedGroups, setCollapsedGroups] = useUserSetting<string[]>('structure.collapsedGroups', ['Schedule', 'Operational EV', 'Materials', 'Financial EV']);
  const [widths, setWidths] = useUserSetting<Record<string, number>>('structure.widths', {});
  const queue = useRef<CellChange[]>([]);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const setExpanded = (e: ExpandedState) => {
    expandedByCode.set(code, e);
    setExpandedState(e);
  };

  const load = useCallback(
    async (refresh = false) => {
      setLoading(true);
      setLoadError(null);
      try {
        const v = await bridge().call('Projects.GetStructure', { code, refresh }, { timeoutMs: 5 * 60_000 });
        setView(v);
        // Pierwsze otwarcie: rozwinięte węzły nakładki, rozwinięcie P1S zwinięte.
        if (!expandedByCode.has(code)) setExpanded(Object.fromEntries(v.rows.filter((r) => r.row.kind === 'objective').map((r) => [r.row.id, true])));
      } catch (e) {
        setLoadError(e instanceof Error ? e.message : String(e));
      } finally {
        setLoading(false);
      }
    },
    [code], // eslint-disable-line react-hooks/exhaustive-deps
  );
  useEffect(() => void load(), [load]);

  const tree = draft.tree;
  const rows = useMemo(() => (view ? composeRows(view.rows, tree, draft.original ?? view.nodes) : []), [view, tree, draft.original]);
  const local = useMemo(() => (tree ? localIssues(tree) : []), [tree]);

  // Kontrola nakładki w C# po zmianach drzewa (element w nakładce innego programu itd.).
  useEffect(() => {
    if (!tree || draft.changes === 0) return setIssues([]);
    const t = setTimeout(() => bridge().call('Projects.ValidateObjectives', { code, nodes: [...tree] }).then(setIssues).catch(() => undefined), 700);
    return () => clearTimeout(t);
  }, [code, tree, draft.changes]);

  const record = (action: Action) => {
    setHistory((h) => [...h, action].slice(-200));
    setFuture([]);
  };
  const applyTree = (next: typeof tree) => {
    if (!next || next === tree) return;
    draft.apply(next);
    record({ kind: 'tree' });
  };

  // ---------- zapis komórek (od razu, paczkami) ----------
  const flush = useCallback(async () => {
    const batch = queue.current;
    queue.current = [];
    if (batch.length === 0) return;
    const byRow = new Map<string, Record<string, string | null>>();
    for (const c of batch) byRow.set(c.row.id, { ...(byRow.get(c.row.id) ?? {}), [c.column.key]: c.value === '' ? null : c.value });
    try {
      const result = await bridge().call('Projects.SaveStructureCells', { code, edits: [...byRow].map(([rowId, changes]) => ({ rowId, changes })) }, { timeoutMs: 120_000 });
      const failed = new Map(result.results.filter((r) => !r.saved).map((r) => [r.id, r.message]));
      setCellStates((states) => {
        const next = new Map(states);
        for (const c of batch) {
          const key = cellKey(c.row.id, c.column.key);
          if (failed.has(c.row.id)) next.set(key, { value: c.value, state: 'error', message: failed.get(c.row.id) });
          else next.delete(key);
        }
        return next;
      });
      setView(result.view);
      const ok = result.results.filter((r) => r.saved);
      setNotice(failed.size > 0 ? `Nie zapisano (${failed.size}): ${[...failed.values()].slice(0, 2).join(' · ')}` : ok.length > 1 ? `Zapisano wierszy: ${ok.length}.` : (ok[0]?.message ?? ''));
    } catch (error) {
      setCellStates((states) => {
        const next = new Map(states);
        for (const c of batch) next.set(cellKey(c.row.id, c.column.key), { value: c.value, state: 'error', message: error instanceof Error ? error.message : String(error) });
        return next;
      });
      notifyError('Zapis komórek nie powiódł się', error);
    }
  }, [code, notifyError]);

  const sendCells = (changes: CellChange[], log = true) => {
    if (changes.length === 0) return;
    setCellStates((states) => {
      const next = new Map(states);
      for (const c of changes) next.set(cellKey(c.row.id, c.column.key), { value: c.value, state: 'saving' });
      return next;
    });
    queue.current.push(...changes);
    if (timer.current) clearTimeout(timer.current);
    timer.current = setTimeout(() => void flush(), SAVE_DELAY);
    if (log) record({ kind: 'cells', changes });
  };

  /** Zmiany z tabeli: nazwa i P1S węzła nakładki – drzewo robocze; pozostałe komórki – zapis od razu (odznaczenie WP z budżetem – potwierdzenie). */
  const onChange = (changes: CellChange[]) => {
    if (!tree) return;
    let next = tree;
    const cells: CellChange[] = [];
    for (const c of changes) {
      if (c.row.node && (c.column.key === 'Name' || c.column.key === 'P1s')) {
        if (c.column.key === 'Name' && !c.value.trim()) continue;
        next = updateNode(next, c.row.node.key, c.column.key === 'Name' ? { name: c.value.trim() } : { legacyWbs: c.value.trim() || null });
      } else if (!c.row.pending) cells.push(c);
    }
    applyTree(next);
    const risky = cells.filter((c) => c.column.key === 'Wp' && c.value === 'false' && (c.row.row['bac'] || c.row.row['bacHours'] || c.row.row['start']));
    if (risky.length > 0) setConfirmWp(cells);
    else sendCells(cells);
  };

  const undo = () => {
    const last = history[history.length - 1];
    if (!last) return;
    setHistory((h) => h.slice(0, -1));
    setFuture((f) => [last, ...f]);
    if (last.kind === 'tree') draft.undo();
    else sendCells(last.changes.map((c) => ({ ...c, value: c.previous, previous: c.value })), false);
  };
  const redo = () => {
    const next = future[0];
    if (!next) return;
    setFuture((f) => f.slice(1));
    setHistory((h) => [...h, next]);
    if (next.kind === 'tree') draft.redo();
    else sendCells(next.changes, false);
  };

  // ---------- polecenia drzewa ----------
  const sel = selection;
  const single = sel.length === 1 ? tree?.find((n) => n.key === sel[0]) : undefined;
  const addVirtual = () => {
    if (!tree) return;
    const parentKey = single ? (single.parentKey ?? null) : null;
    const index = single ? children(tree, parentKey).findIndex((n) => n.key === single.key) + 1 : Number.MAX_SAFE_INTEGER;
    applyTree(addNode(tree, virtualNode(newKey(tree), parentKey, 'Nowy węzeł'), index));
    setNotice('Dodano węzeł wirtualny – wpisz nazwę w kolumnie WBS Name (Enter / F2).');
  };
  const doGroup = () => {
    if (!tree || sel.length === 0) return;
    const result = group(tree, sel, 'Nowa grupa');
    applyTree(result.tree);
    if (result.groupKey != null) setExpanded({ ...(expanded as Record<string, boolean>), [`po:${result.groupKey}`]: true });
    setNotice(`Zgrupowano ${plural(sel.length, 'węzeł', 'węzły', 'węzłów')} w „Nowa grupa” – zmień nazwę w kolumnie WBS Name.`);
  };
  const doRemove = () => {
    if (!tree || sel.length === 0) return;
    applyTree(removeNodes(tree, sel));
    notify({ tone: 'info', title: `Usunięto ${plural(sel.length, 'węzeł', 'węzły', 'węzłów')} ze struktury`, message: 'Elementy podrzędne przeszły poziom wyżej. Ctrl+Z – cofnij.' });
  };

  const saveStructure = async () => {
    if (!tree) return;
    setSaving(true);
    setConflict(null);
    try {
      const result = await bridge().call('Projects.SaveObjectives', { code, nodes: [...tree] }, { timeoutMs: 120_000 });
      setIssues(result.issues);
      if (result.saved) {
        notify({ tone: 'ok', title: 'Zapisano strukturę', message: `węzły nowe: ${result.added}, zmienione: ${result.updated}, usunięte: ${result.removed}` });
        setHistory((h) => h.filter((a) => a.kind !== 'tree'));
        setFuture([]);
        await draft.reset();
        await load();
      } else if (result.conflict) setConflict(result.conflict);
      else notify({ tone: 'error', title: 'Nie zapisano struktury – popraw błędy', message: result.issues.filter((i) => i.level === 'error').map((i) => `${i.element ?? ''} ${i.message}`).slice(0, 3).join(' · ') });
    } catch (error) {
      notifyError('Zapis struktury nie powiódł się', error);
    } finally {
      setSaving(false);
    }
  };

  const onKeyDown = (e: ReactKeyboardEvent) => {
    if ((e.target as HTMLElement).tagName === 'INPUT') return;
    const ctrl = e.ctrlKey || e.metaKey;
    const run = (fn: () => void) => {
      e.preventDefault();
      fn();
    };
    if (ctrl && e.key.toLowerCase() === 'z') run(e.shiftKey ? redo : undo);
    else if (ctrl && e.key.toLowerCase() === 'y') run(redo);
    else if (ctrl && e.key.toLowerCase() === 'g') run(doGroup);
    else if (ctrl && e.key.toLowerCase() === 'm') run(() => sel.length && setMoveOpen(true));
    else if (e.key === 'Insert') run(addVirtual);
    else if (ctrl && e.key === 'Delete') run(doRemove);
    else if (e.altKey && e.key === 'ArrowUp' && tree) run(() => applyTree(shift(tree, sel, -1)));
    else if (e.altKey && e.key === 'ArrowDown' && tree) run(() => applyTree(shift(tree, sel, 1)));
    else if (e.altKey && e.shiftKey && e.key === 'ArrowLeft' && tree) run(() => applyTree(outdent(tree, sel)));
  };

  if (loading && !view) return <LoadingIndicator label="Wczytywanie struktury – nakładka, P1S, koszty ACTUALS, produkcja PZLPROD…" />;
  if (loadError && !view) return <Alert tone="error" title="Nie udało się wczytać struktury" action={<Button onClick={() => void load()}>Ponów</Button>}>{loadError}</Alert>;
  if (!view || !tree) return <LoadingIndicator label="Wczytywanie struktury…" />;

  const none = sel.length === 0;
  const errors = local.length + issues.filter((i) => i.level === 'error').length;
  const saving_cells = [...cellStates.values()].filter((s) => s.state === 'saving').length;
  const failed_cells = [...cellStates.values()].filter((s) => s.state === 'error').length;

  return (
    <div className="st" onKeyDown={onKeyDown}>
      <div className="st-toolbar" role="toolbar" aria-label="Polecenia struktury">
        <div className="st-toolbar__group">
          <Button size="sm" icon="back" onClick={undo} disabled={history.length === 0} title="Cofnij ostatnią zmianę – komórki albo struktury (Ctrl+Z)">Cofnij</Button>
          <Button size="sm" onClick={redo} disabled={future.length === 0} title="Ponów (Ctrl+Y)">Ponów</Button>
        </div>
        <div className="st-toolbar__group" aria-label="Struktura">
          <Button size="sm" icon="sparkle" onClick={addVirtual} title="Nowy węzeł wirtualny za zaznaczonym (Insert)">Węzeł wirtualny</Button>
          <Button size="sm" icon="file" onClick={() => setElementOpen(true)} title="Nowy element CES">Element CES</Button>
          <Button size="sm" icon="layers" onClick={doGroup} disabled={none} title="Grupuj zaznaczone wiersze w nowy węzeł wirtualny (Ctrl+G)">Grupuj</Button>
          <Button size="sm" icon="next" onClick={() => setMoveOpen(true)} disabled={none} title="Przenieś zaznaczone pod wybrany węzeł (Ctrl+M)">Przenieś do…</Button>
          <Button size="sm" icon="up" onClick={() => applyTree(shift(tree, sel, -1))} disabled={none} title="Wyżej wśród rodzeństwa (Alt+↑)" aria-label="Wyżej" />
          <Button size="sm" icon="down" onClick={() => applyTree(shift(tree, sel, 1))} disabled={none} title="Niżej wśród rodzeństwa (Alt+↓)" aria-label="Niżej" />
          <Button size="sm" onClick={() => applyTree(outdent(tree, sel))} disabled={none} title="Poziom wyżej – za węzłem nadrzędnym (Alt+Shift+←)">Poziom wyżej</Button>
          <Button size="sm" variant="danger" icon="x" onClick={doRemove} disabled={none} title="Usuń zaznaczone węzły ze struktury – elementy podrzędne przechodzą poziom wyżej (Ctrl+Delete)">Usuń węzeł</Button>
        </div>
        <div className="st-toolbar__group">
          <Button size="sm" icon="down" onClick={() => setExpanded(true)} title="Rozwiń wszystkie wiersze (także P1S)">Rozwiń wszystko</Button>
          <Button size="sm" icon="up" onClick={() => setExpanded({})} title="Zwiń wszystkie wiersze">Zwiń wszystko</Button>
          <Button size="sm" icon="refresh" onClick={() => void load(true)} busy={loading} title="Ponowny odczyt struktury P1S (PZLPROD), produkcji i kosztów ACWP">Odśwież P1S i koszty</Button>
        </div>
        <span className="ui-grow" />
        <SearchInput value={search} onChange={setSearch} placeholder="Szukaj: nazwa, CES, P1S, WP, CAM" label="Szukaj w strukturze" />
      </div>

      <div className="st-status">
        <span className="muted">
          WP {view.summary.wps} · CAM {view.summary.cams}
          {view.summary.elementsWithoutWp > 0 && <span className="st-warn"> · elementy bez WP {view.summary.elementsWithoutWp}</span>}
          {view.summary.wpsWithoutBudget > 0 && <span className="st-warn"> · WP bez budżetu {view.summary.wpsWithoutBudget}</span>}
          {view.currency && ` · waluta ${view.currency}`}
          {sel.length > 1 && ` · zaznaczone węzły: ${sel.length}`}
        </span>
        <span className="st-status__notice" title={notice}>
          {saving_cells > 0 ? `Zapisywanie (${saving_cells})…` : failed_cells > 0 ? `${failed_cells} komórek nie zapisano – najedź, aby zobaczyć powód` : notice}
        </span>
        {draft.changes > 0 ? (
          <>
            <StatusBadge tone="warning" label={`Struktura: ${plural(draft.changes, 'niezapisana zmiana', 'niezapisane zmiany', 'niezapisanych zmian')}`} />
            {errors > 0 && <StatusBadge tone="error" label={plural(errors, 'błąd', 'błędy', 'błędów')} title={[...local.map((l) => l.message), ...issues.map((i) => `${i.element ?? ''}: ${i.message}`)].join('\n')} />}
            <Button size="sm" onClick={() => setDiscardOpen(true)}>Odrzuć</Button>
            <Button size="sm" variant="primary" icon="check" onClick={saveStructure} busy={saving} disabled={local.length > 0}>Zapisz strukturę</Button>
          </>
        ) : (
          <span className="muted">Struktura zapisana · komórki zapisują się od razu</span>
        )}
        <Button size="sm" icon="external" onClick={onClassic} title="Excel (pobierz / wczytaj strukturę, dołóż z eksportu SAP), import źródeł, okno „Zmiany ACWP” – dotychczasowy ekran">Więcej (Excel…)</Button>
      </div>

      {conflict && (
        <Alert tone="error" title="Nie zapisano – strukturę zmienił w międzyczasie ktoś inny" action={<Button onClick={() => void draft.reset().then(() => load())}>Wczytaj aktualną</Button>}>
          {conflict} Wczytanie aktualnej wersji odrzuci niezapisane zmiany struktury.
        </Alert>
      )}
      {view.costsError && <Alert tone="warning">{view.costsError}</Alert>}
      {view.mappingInfo && <Alert tone="warning">{view.mappingInfo}</Alert>}

      <StructureGrid
        rows={rows}
        columns={view.columns}
        groups={view.groups}
        lookups={view.lookups}
        collapsedGroups={collapsedGroups}
        onToggleGroup={(g) => setCollapsedGroups(collapsedGroups.includes(g) ? collapsedGroups.filter((x) => x !== g) : [...collapsedGroups, g])}
        widths={widths}
        onWidths={setWidths}
        search={search}
        cellStates={cellStates}
        expanded={expanded}
        onExpanded={setExpanded}
        onChange={onChange}
        onSelectionNodes={setSelection}
        canDrop={(keys, parentKey) => canMove(tree, keys, parentKey)}
        onDrop={(keys, drop) => {
          const target = dropTarget(tree, keys, drop);
          applyTree(moveNodes(tree, keys, target.parentKey, target.index));
        }}
        onNotice={setNotice}
      />

      <MoveDialog open={moveOpen} tree={tree} keys={sel} onClose={() => setMoveOpen(false)} onMove={(parentKey) => { applyTree(moveNodes(tree, sel, parentKey, Number.MAX_SAFE_INTEGER)); setMoveOpen(false); }} />
      <ElementDialog
        open={elementOpen}
        tree={tree}
        onClose={() => setElementOpen(false)}
        onAdd={(f) => {
          const parentKey = single ? (single.isVirtual ? single.key : (single.parentKey ?? null)) : null;
          applyTree(addNode(tree, { ...virtualNode(newKey(tree), parentKey, f.name), isVirtual: false, wbsElement: f.wbsElement, legacyWbs: f.legacyWbs || null }));
          setElementOpen(false);
        }}
      />
      <Modal
        open={confirmWp !== null}
        title="Odznaczyć WP z budżetem?"
        onClose={() => setConfirmWp(null)}
        footer={
          <>
            <Button onClick={() => setConfirmWp(null)}>Zostaw WP</Button>
            <Button variant="danger" onClick={() => { sendCells(confirmWp!); setConfirmWp(null); }}>Odznacz i usuń budżet</Button>
          </>
        }
      >
        Odznaczenie WP usuwa jego przypisanie (CAM, Cost Category, MPK) oraz budżet i daty z „Harmonogram i budżet”. Ctrl+Z przywróci znacznik, ale budżet trzeba będzie wpisać ponownie.
      </Modal>
      <Modal
        open={discardOpen}
        title="Odrzucić niezapisane zmiany struktury?"
        onClose={() => setDiscardOpen(false)}
        footer={
          <>
            <Button onClick={() => setDiscardOpen(false)}>Anuluj</Button>
            <Button variant="danger" onClick={() => { setDiscardOpen(false); setHistory((h) => h.filter((a) => a.kind !== 'tree')); void draft.reset(); }}>Odrzuć {draft.changes}</Button>
          </>
        }
      >
        Struktura wróci do wersji zapisanej w bazie. Zapisane komórki (WP, CAM, budżet…) zostają.
      </Modal>
    </div>
  );
}
