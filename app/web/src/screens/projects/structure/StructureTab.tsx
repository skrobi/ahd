import type { ExpandedState } from '@tanstack/react-table';
import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { ObjectivesIssue } from '../../../bridge/contracts/objectives';
import type { NewElementCandidate, StructureColumn, StructureFileSummary, StructureView } from '../../../bridge/contracts/structure';
import { useUserSetting } from '../../../settings/userSettings';
import { Alert, Button, LoadingIndicator, Menu, MenuButton, Modal, SearchInput, StatusBadge, useNotify, type MenuItem } from '../../../ui/components';
import { navigate } from '../../../router/router';
import { plural } from '../../dashboard/dashboard';
import { setAcwpEntry } from '../acwp/acwp';
import { addNode, canMove, children, dropTarget, group, localIssues, moveNodes, newKey, outdent, removeNodes, shift, updateNode, virtualNode } from '../objectives/tree';
import { useObjectivesDraft } from '../objectives/useObjectivesDraft';
import type { Tree } from '../objectives/tree';
import { ElementDialog, HelpDialog, MoveDialog, StructureFileDialog } from './dialogs';
import { ACWP_COLUMNS, composeRows, wpBlocked, type GridRow } from './model';
import { cellKey, StructureGrid, type CellChange, type CellState, type GridMenu } from './StructureGrid';
import './structure.css';

/** Wpis historii cofania: zmiana drzewa (cofa wersja robocza) albo komórki zapisane w bazie (cofnięcie zapisuje poprzednie wartości). */
type Action = { kind: 'tree' } | { kind: 'cells'; changes: CellChange[] };

const expandedByCode = new Map<string, ExpandedState>();
/** Tryb edycji per program (przeżywa przełączanie zakładek – jak wersja robocza drzewa). */
const editingByCode = new Map<string, boolean>();
type Confirm = { title: string; body: string; label: string; danger?: boolean; run: () => void };
const SAVE_DELAY = 250;

/**
 * Zakładka Struktura ekranu programu: jedna tabela – nakładka Performance Objectives z rozwinięciem P1S i kolumnami WP, CAM,
 * Cost Category, Baseline, Schedule, Operational EV, Materials, Financial EV.
 * Podgląd – tylko przeglądanie (wyszukiwanie, kopiowanie, Excel, „Zmiany ACWP”). Tryb edycji („Edytuj strukturę”): komórki (WP,
 * CAM, budżet, daty…) zapisują się od razu; zmiany drzewa (przeciąganie, polecenia z menu PPM, węzły wirtualne, nazwa, element CES
 * i P1S węzła, nowe elementy z ACTUALS, Excel Performance Objectives) – „Zapisz strukturę”.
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
  const [discardOpen, setDiscardOpen] = useState(false);
  const [confirmWp, setConfirmWp] = useState<CellChange[] | null>(null);
  const [editing, setEditingState] = useState(() => editingByCode.get(code) ?? false);
  const [menu, setMenu] = useState<GridMenu | null>(null);
  const [editRequest, setEditRequest] = useState<{ rowId: string; column: string; seq: number } | null>(null);
  const [elementParent, setElementParent] = useState<number | null | undefined>(undefined);
  const [helpOpen, setHelpOpen] = useState(false);
  const [leaveOpen, setLeaveOpen] = useState(false);
  const [confirm, setConfirm] = useState<Confirm | null>(null);
  const [fileSummary, setFileSummary] = useState<StructureFileSummary | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [hidden, setHidden] = useUserSetting<string[]>('structure.hiddenColumns', ['PerformanceObligation']);
  const [history, setHistory] = useState<Action[]>([]);
  const [future, setFuture] = useState<Action[]>([]);
  const [expanded, setExpandedState] = useState<ExpandedState>(() => expandedByCode.get(code) ?? {});
  const [collapsedGroups, setCollapsedGroups] = useUserSetting<string[]>('structure.collapsedGroups', ['Schedule', 'Operational EV', 'Materials', 'Financial EV']);
  const [widths, setWidths] = useUserSetting<Record<string, number>>('structure.widths', {});
  const queue = useRef<CellChange[]>([]);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const setEditing = (on: boolean) => {
    editingByCode.set(code, on);
    setEditingState(on);
    setNotice('');
  };
  // Niezapisane zmiany drzewa (np. po powrocie na zakładkę) – zawsze w trybie edycji.
  useEffect(() => {
    if (draft.changes > 0 && !editing) setEditing(true);
  }, [draft.changes]); // eslint-disable-line react-hooks/exhaustive-deps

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
  const rows = useMemo(
    () => (view ? composeRows(view.rows, tree, draft.original ?? view.nodes, editing, view.candidates ?? []) : []),
    [view, tree, draft.original, editing],
  );
  // Kolumny: ukryte przez użytkownika pominięte; w trybie edycji element CES węzła – edytowalny (drzewo robocze).
  const columns = useMemo<StructureColumn[]>(
    () => (view ? view.columns.filter((c) => c.key === 'Name' || !hidden.includes(c.key)).map((c) => (editing && c.key === 'WbsElement' ? { ...c, editor: 'text' } : c)) : []),
    [view, hidden, editing],
  );
  const candidates = useMemo(() => {
    const inTree = new Set((tree ?? []).map((n) => n.wbsElement?.toUpperCase()));
    return (view?.candidates ?? []).filter((c) => !inTree.has(c.wbsElement.toUpperCase()));
  }, [view, tree]);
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

  /** Zmiany z tabeli: nazwa, element CES i P1S węzła nakładki – drzewo robocze; pozostałe komórki – zapis od razu (odznaczenie WP z budżetem – potwierdzenie). */
  const onChange = (changes: CellChange[]) => {
    if (!tree || !editing) return;
    let next = tree;
    const cells: CellChange[] = [];
    for (const c of changes) {
      const key = c.column.key;
      if (c.row.node && (key === 'Name' || key === 'P1s' || key === 'WbsElement')) {
        const v = c.value.trim();
        if ((key === 'Name' || key === 'WbsElement') && !v) continue;
        if (key === 'WbsElement' && next.some((n) => n.key !== c.row.node!.key && n.wbsElement?.toUpperCase() === v.toUpperCase())) {
          setNotice(`Element CES ${v} już jest w nakładce.`);
          continue;
        }
        next = updateNode(next, c.row.node.key, key === 'Name' ? { name: v } : key === 'WbsElement' ? { wbsElement: v } : { legacyWbs: v || null });
      } else if (!c.row.pending && !c.row.candidate) cells.push(c);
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
    addVirtualAt(parentKey, index);
  };
  const doGroupKeys = (keys: number[]) => {
    if (!tree || keys.length === 0) return;
    const result = group(tree, keys, 'Nowa grupa');
    applyTree(result.tree);
    if (result.groupKey != null) {
      setExpanded({ ...(expanded === true ? {} : expanded), [`po:${result.groupKey}`]: true });
      setEditRequest({ rowId: `po:${result.groupKey}`, column: 'Name', seq: Date.now() });
    }
    setNotice(`Zgrupowano ${plural(keys.length, 'węzeł', 'węzły', 'węzłów')} w „Nowa grupa” – wpisz nazwę.`);
  };
  const doRemoveKeys = (keys: number[]) => {
    if (!tree || keys.length === 0) return;
    applyTree(removeNodes(tree, keys));
    notify({ tone: 'info', title: `Usunięto ${plural(keys.length, 'węzeł', 'węzły', 'węzłów')} ze struktury`, message: 'Elementy podrzędne przeszły poziom wyżej. Ctrl+Z – cofnij.' });
  };
  const doGroup = () => doGroupKeys(sel);
  const doRemove = () => doRemoveKeys(sel);

  /** Nowy węzeł wirtualny: obok zaznaczonego (Insert) albo wewnątrz węzła (PPM) – od razu edycja nazwy. */
  const addVirtualAt = (parentKey: number | null, index: number) => {
    if (!tree) return;
    const key = newKey(tree);
    applyTree(addNode(tree, virtualNode(key, parentKey, 'Nowy węzeł'), index));
    if (parentKey != null) setExpanded({ ...(expanded === true ? {} : expanded), [`po:${parentKey}`]: true });
    setEditRequest({ rowId: `po:${key}`, column: 'Name', seq: Date.now() });
    setNotice('Dodano węzeł wirtualny – wpisz nazwę.');
  };
  /** Nowe elementy PSP z ACTUALS → elementy CES pod węzłem rodzica (nazwa = element; do zmiany), zapis – „Zapisz strukturę”. */
  const addCandidates = (list: NewElementCandidate[]) => {
    if (!tree || list.length === 0) return;
    let next: Tree = tree;
    for (const c of list) {
      if (next.some((n) => n.wbsElement?.toUpperCase() === c.wbsElement.toUpperCase())) continue;
      next = addNode(next, { ...virtualNode(newKey(next), c.parentKey, c.wbsElement), isVirtual: false, wbsElement: c.wbsElement, projectDefinition: c.wbsElement.split('.')[0] ?? null, legacyWbs: null }, Number.MAX_SAFE_INTEGER);
    }
    applyTree(next);
    setNotice(`Dodano ${plural(list.length, 'nowy element', 'nowe elementy', 'nowych elementów')} z ACTUALS – zmień nazwy, zapisz strukturę.`);
  };
  const moveTo = (direction: -1 | 1 | 'first' | 'last', keys = sel) => tree && applyTree(shift(tree, keys, direction));

  // ---------- pliki (okna otwiera C#) ----------
  const runFile = async (label: string, fn: () => Promise<void>) => {
    setBusy(label);
    try {
      await fn();
    } catch (error) {
      notifyError(`${label} – nie powiodło się`, error);
    } finally {
      setBusy(null);
    }
  };
  const exportExcel = () =>
    runFile('Pobierz do Excela', async () => {
      const r = await bridge().call('Projects.ExportStructure', { code }, { timeoutMs: 10 * 60_000 });
      notify({ tone: r.done ? 'ok' : 'info', title: r.done ? 'Pobrano strukturę do Excela' : 'Pobieranie anulowane', message: r.path ? `${r.message} ${r.path}` : r.message });
    });
  const readStructureFile = () =>
    runFile('Wczytaj strukturę z Excela', async () => {
      const r = await bridge().call('Projects.ReadStructureFile', { code }, { timeoutMs: 10 * 60_000 });
      if (r.done && r.token) setFileSummary(r);
      else notify({ tone: r.done ? 'info' : 'info', title: r.done ? 'Brak zmian' : 'Wczytywanie anulowane', message: [r.message, ...r.problems.slice(0, 3)].join(' · ') });
    });
  const applyStructureFile = () =>
    runFile('Zapis struktury z pliku', async () => {
      const r = await bridge().call('Projects.ApplyStructureFile', { code, token: fileSummary!.token! }, { timeoutMs: 10 * 60_000 });
      setView(r.view);
      setFileSummary(null);
      const failed = r.results.filter((x) => !x.saved);
      notify({ tone: failed.length ? 'warning' : 'ok', title: 'Zapisano strukturę z pliku', message: failed.length ? `Nie zapisano (${failed.length}): ${failed.slice(0, 2).map((f) => f.message).join(' · ')}` : `Zapisano wierszy: ${r.results.length}.` });
    });
  const readObjectives = (mode: 'add' | 'replace') =>
    runFile(mode === 'add' ? 'Dołóż z Excela' : 'Wczytaj Excel – podmiana', async () => {
      const r = await bridge().call('Projects.ReadObjectivesFile', { code, mode, nodes: [...(tree ?? [])] }, { timeoutMs: 10 * 60_000 });
      if (r.done && r.nodes) applyTree(r.nodes);
      notify({ tone: r.done ? 'ok' : 'info', title: mode === 'add' ? 'Dołóż z Excela' : 'Wczytaj Excel – podmiana', message: r.message });
    });
  const importSources = () =>
    runFile('Importuj źródła', async () => {
      const r = await bridge().call('Projects.ImportSources', { code }, { timeoutMs: 60 * 60_000 });
      notify({ tone: r.done ? 'ok' : 'warning', title: 'Import źródeł', message: r.message });
      if (r.done) await load();
    });
  // „Zmiany ACWP” – ekran /projects/<kod>/acwp z zakresem komórki (rodzaj kolumny, elementy WBS wiersza z poddrzewem).
  const showAcwp = (row: GridRow, column: string) =>
    runFile('Zmiany ACWP', async () => {
      const scope = await bridge().call('Projects.AcwpScope', { code, rowId: row.id, column });
      setAcwpEntry(code, { ...scope, from: 'structure' });
      navigate(`/projects/${encodeURIComponent(code)}/acwp`);
    });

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
    if ((e.target as HTMLElement).tagName === 'INPUT' || !editing) return;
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
    else if (e.altKey && e.key === 'Home' && tree) run(() => moveTo('first'));
    else if (e.altKey && e.key === 'End' && tree) run(() => moveTo('last'));
    else if (ctrl && e.key === 'Delete') run(doRemove);
    else if (e.altKey && e.key === 'ArrowUp' && tree) run(() => moveTo(-1));
    else if (e.altKey && e.key === 'ArrowDown' && tree) run(() => moveTo(1));
    else if (e.altKey && e.shiftKey && e.key === 'ArrowLeft' && tree) run(() => applyTree(outdent(tree, sel)));
  };

  if (loading && !view) return <LoadingIndicator label="Wczytywanie struktury – nakładka, P1S, koszty ACTUALS, produkcja PZLPROD…" />;
  if (loadError && !view) return <Alert tone="error" title="Nie udało się wczytać struktury" action={<Button onClick={() => void load()}>Ponów</Button>}>{loadError}</Alert>;
  if (!view || !tree) return <LoadingIndicator label="Wczytywanie struktury…" />;

  const errors = local.length + issues.filter((i) => i.level === 'error').length;
  const saving_cells = [...cellStates.values()].filter((s) => s.state === 'saving').length;
  const failed_cells = [...cellStates.values()].filter((s) => s.state === 'error').length;
  const allNodes = (to: boolean) => setExpanded(to ? true : {});
  const openElement = (parentKey: number | null) => setElementParent(parentKey);
  const wpColumn = view.columns.find((c) => c.key === 'Wp');

  const finishEditing = () => (draft.changes > 0 ? setLeaveOpen(true) : setEditing(false));
  const discard = () => {
    setHistory((h) => h.filter((a) => a.kind !== 'tree'));
    void draft.reset();
  };

  /** Menu PPM: podgląd – kopiowanie, „Zmiany ACWP”, rozwijanie; edycja – także polecenia drzewa i WP wiersza. */
  const menuItems = (m: GridMenu): MenuItem[] => {
    const row = m.row;
    const view_items: MenuItem[] = [
      { label: 'Kopiuj', icon: 'file', shortcut: 'Ctrl+C', onSelect: () => document.execCommand('copy') },
      ...(ACWP_COLUMNS.includes(m.column.key) && !row.candidate
        ? [{ label: `Zmiany ACWP – ${m.column.header}…`, icon: 'history' as const, onSelect: () => void showAcwp(row, m.column.key) }]
        : []),
      { separator: true },
      { label: 'Rozwiń wszystko', icon: 'down', onSelect: () => allNodes(true) },
      { label: 'Zwiń wszystko', icon: 'up', onSelect: () => allNodes(false) },
    ];
    if (!editing) return [...view_items, { separator: true }, { label: 'Edytuj strukturę', icon: 'settings', onSelect: () => setEditing(true) }];
    if (row.candidate) {
      const c = row.candidate;
      const siblings = candidates.filter((x) => x.parentKey === c.parentKey);
      return [
        { label: 'Dodaj do struktury', icon: 'sparkle', onSelect: () => addCandidates([c]) },
        { label: `Dodaj wszystkie nowe pod „${c.parentName}” (${siblings.length})`, disabled: siblings.length < 2, onSelect: () => addCandidates(siblings) },
        { label: `Dodaj wszystkie nowe z ACTUALS (${candidates.length})`, disabled: candidates.length < 2, onSelect: () => addCandidates(candidates) },
        ...view_items,
      ];
    }
    const items: MenuItem[] = [];
    if (wpColumn && !row.pending) {
      const canWp = row.editable.includes('Wp');
      items.push({
        label: row.row.wp ? `Odznacz WP ${row.row.wp}` : 'Zaznacz jako WP',
        icon: 'check',
        shortcut: 'Spacja',
        disabled: !canWp,
        hint: wpBlocked(row.row),
        onSelect: () => onChange([{ row, column: wpColumn, value: row.row.wp ? 'false' : 'true', previous: row.row.wp ? 'true' : 'false' }]),
      });
    }
    const node = row.node;
    if (node && tree) {
      const keys = m.nodes.length > 0 ? m.nodes : [node.key];
      const many = keys.length > 1 ? ` (${keys.length})` : '';
      const siblings = children(tree, node.parentKey ?? null);
      const position = siblings.findIndex((n) => n.key === node.key);
      if (items.length) items.push({ separator: true });
      items.push(
        { label: 'Zmień nazwę', icon: 'file', shortcut: 'F2', onSelect: () => setEditRequest({ rowId: row.id, column: 'Name', seq: Date.now() }) },
        { label: 'Nowy węzeł wirtualny obok', icon: 'folder', shortcut: 'Insert', onSelect: () => addVirtualAt(node.parentKey ?? null, position + 1) },
        { label: 'Nowy węzeł wirtualny wewnątrz', icon: 'folder', onSelect: () => addVirtualAt(node.key, Number.MAX_SAFE_INTEGER) },
        { label: 'Nowy element CES…', icon: 'file', onSelect: () => openElement(node.isVirtual ? node.key : (node.parentKey ?? null)) },
        { separator: true },
        { label: `Grupuj w nowy węzeł${many}`, icon: 'layers', shortcut: 'Ctrl+G', onSelect: () => doGroupKeys(keys) },
        { label: `Przenieś do…${many}`, icon: 'next', shortcut: 'Ctrl+M', onSelect: () => (setSelection(keys), setMoveOpen(true)) },
        { label: 'Wyżej', icon: 'up', shortcut: 'Alt+↑', disabled: position <= 0, onSelect: () => moveTo(-1, keys) },
        { label: 'Niżej', icon: 'down', shortcut: 'Alt+↓', disabled: position >= siblings.length - 1, onSelect: () => moveTo(1, keys) },
        { label: 'Na początek', shortcut: 'Alt+Home', disabled: position <= 0, onSelect: () => moveTo('first', keys) },
        { label: 'Na koniec', shortcut: 'Alt+End', disabled: position >= siblings.length - 1, onSelect: () => moveTo('last', keys) },
        { label: 'Poziom wyżej', icon: 'back', shortcut: 'Alt+Shift+←', disabled: node.parentKey == null, onSelect: () => applyTree(outdent(tree, keys)) },
        { separator: true },
        { label: `Usuń węzeł${many}`, icon: 'x', shortcut: 'Ctrl+Delete', danger: true, onSelect: () => doRemoveKeys(keys) },
      );
    }
    return [...items, ...(items.length ? [{ separator: true } as MenuItem] : []), ...view_items.filter((i, n) => n > 0 || !i.separator)];
  };

  const columnItems: MenuItem[] = view.columns
    .filter((c) => c.key !== 'Name')
    .map((c) => ({
      label: `${c.header}${collapsedGroups.includes(c.group) ? ` (${c.group} – zwinięta)` : ''}`,
      icon: hidden.includes(c.key) ? undefined : 'check',
      onSelect: () => setHidden(hidden.includes(c.key) ? hidden.filter((k) => k !== c.key) : [...hidden, c.key]),
    }));

  const excelItems: MenuItem[] = [
    { label: 'Pobierz strukturę do Excela…', icon: 'download', onSelect: () => void exportExcel() },
    { separator: true },
    { label: 'Wczytaj strukturę z Excela (WP, CAM, budżet)…', icon: 'file', onSelect: () => void readStructureFile() },
    { separator: true },
    { label: 'Dołóż elementy z Excela (eksport SAP)…', icon: 'layers', onSelect: () => void readObjectives('add') },
    {
      label: 'Wczytaj Excel – podmiana nakładki…',
      icon: 'refresh',
      onSelect: () =>
        setConfirm({
          title: 'Podmienić nakładkę z Excela?',
          body: 'Węzły zostaną zastąpione strukturą z pliku (eksport WBS z SAP). Węzły wirtualne i ręczne zmiany nie są przenoszone – razem z nimi przepadają WP z numerem wirtualnym. Zmiana trafia do wersji roboczej – „Zapisz strukturę” albo „Odrzuć”.',
          label: 'Wybierz plik…',
          run: () => void readObjectives('replace'),
        }),
    },
    {
      label: 'Wyczyść nakładkę',
      icon: 'x',
      danger: true,
      disabled: tree.length === 0,
      onSelect: () =>
        setConfirm({
          title: 'Wyczyścić nakładkę programu?',
          body: 'Wszystkie węzły znikną z wersji roboczej struktury (WP, CAM i budżet zostają w słownikach). Zmiana trafia do wersji roboczej – „Zapisz strukturę” albo „Odrzuć” / Ctrl+Z.',
          label: 'Wyczyść',
          danger: true,
          run: () => applyTree([]),
        }),
    },
  ];

  const addItems: MenuItem[] = [
    { label: 'Węzeł wirtualny', icon: 'folder', shortcut: 'Insert', onSelect: addVirtual },
    { label: 'Element CES…', icon: 'file', onSelect: () => openElement(single ? (single.isVirtual ? single.key : (single.parentKey ?? null)) : null) },
    { separator: true },
    {
      label: `Wszystkie nowe z ACTUALS (${candidates.length})`,
      icon: 'sparkle',
      disabled: candidates.length === 0,
      hint: 'Brak elementów PSP z ACTUALS spoza nakładki, pasujących do węzłów.',
      onSelect: () => addCandidates(candidates),
    },
  ];

  return (
    <div className={`st${editing ? ' is-editing' : ''}`} onKeyDown={onKeyDown}>
      <div className="st-toolbar" role="toolbar" aria-label="Polecenia struktury">
        {editing ? (
          <>
            <div className="st-toolbar__group">
              <span className="st-toolbar__mode">Tryb edycji</span>
              <Button size="sm" icon="check" onClick={finishEditing} title="Wróć do podglądu (niezapisane zmiany struktury – zapisz albo odrzuć)">Zakończ edycję</Button>
            </div>
            <div className="st-toolbar__group">
              <Button size="sm" icon="back" onClick={undo} disabled={history.length === 0} title="Cofnij ostatnią zmianę – komórki albo struktury (Ctrl+Z)">Cofnij</Button>
              <Button size="sm" onClick={redo} disabled={future.length === 0} title="Ponów (Ctrl+Y)">Ponów</Button>
            </div>
            <div className="st-toolbar__group" aria-label="Struktura">
              <MenuButton label="Dodaj" icon="sparkle" items={addItems} title="Nowy węzeł wirtualny, element CES, nowe elementy z ACTUALS. Polecenia wiersza – prawy przycisk myszy.">
                Dodaj{candidates.length > 0 && <span className="sg__badge">{candidates.length} nowe</span>}
              </MenuButton>
              <MenuButton label="Excel" icon="file" items={excelItems} title="Pobierz / wczytaj strukturę, dołóż z eksportu SAP, podmiana, wyczyszczenie nakładki" />
              <Button size="sm" icon="download" onClick={() => void importSources()} busy={busy === 'Importuj źródła'} title="Import źródeł programu (ACTUALS, P1S) – logowanie do SharePoint">Importuj źródła</Button>
            </div>
          </>
        ) : (
          <div className="st-toolbar__group">
            <Button size="sm" variant="primary" icon="settings" onClick={() => setEditing(true)} title="Tryb edycji: WP, CAM, budżet, drzewo struktury, Excel, import źródeł">Edytuj strukturę</Button>
            <Button size="sm" icon="download" onClick={() => void exportExcel()} busy={busy === 'Pobierz do Excela'} title="Pobierz strukturę do Excela (arkusz „Struktura”)">Pobierz do Excela</Button>
          </div>
        )}
        <div className="st-toolbar__group">
          <Button size="sm" icon="down" onClick={() => allNodes(true)} title="Rozwiń wszystkie wiersze (także P1S)">Rozwiń wszystko</Button>
          <Button size="sm" icon="up" onClick={() => allNodes(false)} title="Zwiń wszystkie wiersze">Zwiń wszystko</Button>
          <Button size="sm" icon="refresh" onClick={() => void load(true)} busy={loading} title="Ponowny odczyt struktury P1S (PZLPROD), produkcji i kosztów ACWP">Odśwież P1S i koszty</Button>
          <MenuButton label="Kolumny" icon="grid" items={columnItems} title="Pokaż / ukryj kolumny (zapamiętywane)" />
          <Button size="sm" icon="info" onClick={() => setHelpOpen(true)} title="Skróty klawiszowe i opis kolumn" aria-label="Pomoc">?</Button>
        </div>
        <span className="ui-grow" />
        <SearchInput value={search} onChange={setSearch} placeholder="Szukaj: nazwa, CES, P1S, WP, CAM" label="Szukaj w strukturze" />
      </div>

      <div className="st-status">
        <span className="muted">
          WP {view.summary.wps} · CAM {view.summary.cams}
          {view.summary.elementsWithoutWp > 0 && <span className="st-warn"> · elementy bez WP {view.summary.elementsWithoutWp}</span>}
          {view.summary.wpsWithoutBudget > 0 && <span className="st-warn"> · WP bez budżetu {view.summary.wpsWithoutBudget}</span>}
          {candidates.length > 0 && <span className="st-new"> · nowe z ACTUALS {candidates.length}</span>}
          {view.currency && ` · waluta ${view.currency}`}
          {sel.length > 1 && ` · zaznaczone węzły: ${sel.length}`}
        </span>
        <span className="st-status__notice" title={notice}>
          {busy ? `${busy}…` : saving_cells > 0 ? `Zapisywanie (${saving_cells})…` : failed_cells > 0 ? `${failed_cells} komórek nie zapisano – najedź, aby zobaczyć powód` : notice}
        </span>
        {draft.changes > 0 ? (
          <>
            <StatusBadge tone="warning" label={`Struktura: ${plural(draft.changes, 'niezapisana zmiana', 'niezapisane zmiany', 'niezapisanych zmian')}`} />
            {errors > 0 && <StatusBadge tone="error" label={plural(errors, 'błąd', 'błędy', 'błędów')} title={[...local.map((l) => l.message), ...issues.map((i) => `${i.element ?? ''}: ${i.message}`)].join('\n')} />}
            <Button size="sm" onClick={() => setDiscardOpen(true)}>Odrzuć</Button>
            <Button size="sm" variant="primary" icon="check" onClick={saveStructure} busy={saving} disabled={local.length > 0}>Zapisz strukturę</Button>
          </>
        ) : (
          <span className="muted">{editing ? 'Komórki zapisują się od razu · drzewo – „Zapisz strukturę”' : 'Podgląd – zmiany w trybie edycji'}</span>
        )}
        <Button size="sm" variant="ghost" icon="external" onClick={onClassic} title="Dotychczasowy ekran WPF (wycofanie ekranu webowego)">Klasyczny ekran</Button>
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
        columns={columns}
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
        readOnly={!editing}
        onContextMenu={setMenu}
        onCellAction={(row, column) => void showAcwp(row, column.key)}
        editRequest={editRequest}
      />

      {menu && <Menu items={menuItems(menu)} x={menu.x} y={menu.y} onClose={() => setMenu(null)} label="Polecenia wiersza" />}
      <HelpDialog open={helpOpen} columns={view.columns} groups={view.groups} onClose={() => setHelpOpen(false)} />
      <StructureFileDialog summary={fileSummary} busy={busy === 'Zapis struktury z pliku'} onClose={() => setFileSummary(null)} onApply={() => void applyStructureFile()} />
      <MoveDialog open={moveOpen} tree={tree} keys={sel} onClose={() => setMoveOpen(false)} onMove={(parentKey) => { applyTree(moveNodes(tree, sel, parentKey, Number.MAX_SAFE_INTEGER)); setMoveOpen(false); }} />
      <ElementDialog
        open={elementParent !== undefined}
        tree={tree}
        onClose={() => setElementParent(undefined)}
        onAdd={(f) => {
          applyTree(addNode(tree, { ...virtualNode(newKey(tree), elementParent ?? null, f.name), isVirtual: false, wbsElement: f.wbsElement, legacyWbs: f.legacyWbs || null }));
          setElementParent(undefined);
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
            <Button variant="danger" onClick={() => { setDiscardOpen(false); discard(); }}>Odrzuć {draft.changes}</Button>
          </>
        }
      >
        Struktura wróci do wersji zapisanej w bazie. Zapisane komórki (WP, CAM, budżet…) zostają.
      </Modal>
      <Modal
        open={leaveOpen}
        title="Zakończyć edycję?"
        onClose={() => setLeaveOpen(false)}
        footer={
          <>
            <Button onClick={() => setLeaveOpen(false)}>Zostań w edycji</Button>
            <Button variant="danger" onClick={() => { setLeaveOpen(false); discard(); setEditing(false); }}>Odrzuć zmiany</Button>
            <Button variant="primary" icon="check" disabled={local.length > 0} onClick={() => { setLeaveOpen(false); void saveStructure().then(() => setEditing(false)); }}>Zapisz strukturę</Button>
          </>
        }
      >
        Struktura ma {plural(draft.changes, 'niezapisaną zmianę', 'niezapisane zmiany', 'niezapisanych zmian')}. Komórki (WP, CAM, budżet…) są już zapisane.
      </Modal>
      <Modal
        open={confirm !== null}
        title={confirm?.title ?? ''}
        onClose={() => setConfirm(null)}
        footer={
          <>
            <Button onClick={() => setConfirm(null)}>Anuluj</Button>
            <Button variant={confirm?.danger ? 'danger' : 'primary'} onClick={() => { const c = confirm!; setConfirm(null); c.run(); }}>{confirm?.label}</Button>
          </>
        }
      >
        {confirm?.body}
      </Modal>
    </div>
  );
}
