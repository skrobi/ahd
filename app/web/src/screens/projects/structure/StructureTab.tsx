import type { ExpandedState } from '@tanstack/react-table';
import { useCallback, useEffect, useMemo, useState, type KeyboardEvent as ReactKeyboardEvent } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { ObjectivesIssue } from '../../../bridge/contracts/objectives';
import type { NewElementCandidate, StructureColumn, StructureFileSummary, StructureView } from '../../../bridge/contracts/structure';
import { projectSettingKey, setUserSetting, userSetting, useUserSetting } from '../../../settings/userSettings';
import { Alert, Button, LoadingIndicator, Menu, MenuButton, Modal, SearchInput, StatusBadge, useNotify, type MenuItem } from '../../../ui/components';
import { navigate } from '../../../router/router';
import { plural } from '../../dashboard/dashboard';
import { setAcwpEntry } from '../acwp/acwp';
import { addNode, canMove, children, dropTarget, group, localIssues, moveNodes, newKey, outdent, removeNodes, shift, updateNode, virtualNode } from '../objectives/tree';
import { useObjectivesDraft } from '../objectives/useObjectivesDraft';
import type { Tree } from '../objectives/tree';
import { ElementDialog, HelpDialog, MoveDialog, StructureFileDialog } from './dialogs';
import { StructureCamDialog } from './StructureCamDialog';
import { ACWP_COLUMNS, composeRows, KIND_CAMS, pendingEdits, stageCells, wpBlocked, wpConflict, type GridRow, type PendingCells } from './model';
import { addTask, parentOf, parentRange, removeTasks, taskIssues, taskPatch, taskRowId, updateTask } from './tasks';

import { cellKey, StructureGrid, type CellChange, type CellState, type GridMenu } from './StructureGrid';
import './structure.css';

/** CAM per rodzaj kosztu – w komórce i oknie CAM, bez osobnych kolumn w tabeli i w menu „Kolumny”. */
const KIND_CAM_KEYS = new Set(KIND_CAMS.map((k) => k.key));

/** Wpis historii cofania: zmiana drzewa (cofa wersja robocza) albo zmiana komórek (cofnięcie przywraca poprzednie wartości w zmianach niezapisanych). */
/** Układ kolumn struktury programu (ustawienie użytkownika structure.layout.<program>); brak pola – ostatnio wybrany w innym programie. */
type StructureLayout = { hidden?: string[]; collapsedGroups?: string[]; widths?: Record<string, number> };
type Action = { kind: 'tree' } | { kind: 'cells'; changes: CellChange[] };

const expandedByCode = new Map<string, ExpandedState>();
/** Tryb edycji per program (przeżywa przełączanie zakładek – jak wersja robocza drzewa). */
const editingByCode = new Map<string, boolean>();
/** Niezapisane komórki per program (przeżywają przełączanie zakładek). */
const pendingByCode = new Map<string, PendingCells>();
type Confirm = { title: string; body: string; label: string; danger?: boolean; run: () => void };

/**
 * Zakładka Struktura ekranu programu: jedna tabela – nakładka Performance Objectives z rozwinięciem P1S i kolumnami WP, CAM,
 * Cost Category, Baseline, Schedule, Operational EV, Materials, Financial EV.
 * Podgląd – tylko przeglądanie (wyszukiwanie, kopiowanie, Excel, „Zmiany ACWP”). Tryb edycji („Edytuj strukturę”): zmiany komórek
 * (WP, CAM, budżet, daty…) i drzewa (przeciąganie, polecenia z menu PPM, węzły wirtualne, nazwa, element CES i P1S węzła, nowe
 * elementy z ACTUALS, Excel Performance Objectives) czekają lokalnie – „Zapisz strukturę” zapisuje komórki jedną paczką, potem drzewo.
 */
export function StructureTab({ code }: { code: string }) {
  const draft = useObjectivesDraft(code);
  const { notify, notifyError } = useNotify();
  const [view, setView] = useState<StructureView | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState('');
  const [selection, setSelection] = useState<number[]>([]);
  const [pending, setPendingState] = useState<PendingCells>(() => pendingByCode.get(code) ?? new Map());
  /** Powody odrzucenia komórek przy ostatnim zapisie (komórka zostaje w zmianach niezapisanych). */
  const [cellErrors, setCellErrors] = useState<ReadonlyMap<string, string>>(new Map());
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
  const [history, setHistory] = useState<Action[]>([]);
  const [future, setFuture] = useState<Action[]>([]);
  const [expanded, setExpandedState] = useState<ExpandedState>(() => expandedByCode.get(code) ?? {});
  // Układ kolumn (ukryte, zwinięte grupy, szerokości) – dla użytkownika i programu (structure.layout.<program>); program bez własnego
  // układu – ostatnio wybrany w dowolnym programie (structure.hiddenColumns / collapsedGroups / widths), potem domyślny.
  const layoutKey = projectSettingKey('structure.layout', code);
  const [layout] = useUserSetting<StructureLayout>(layoutKey, {});
  const [lastHidden] = useUserSetting<string[]>('structure.hiddenColumns', ['PerformanceObligation']);
  const [lastCollapsed] = useUserSetting<string[]>('structure.collapsedGroups', ['Schedule', 'Operational EV', 'Materials', 'Financial EV']);
  const [lastWidths] = useUserSetting<Record<string, number>>('structure.widths', {});
  const hidden = layout.hidden ?? lastHidden;
  const collapsedGroups = layout.collapsedGroups ?? lastCollapsed;
  const widths = layout.widths ?? lastWidths;
  const setLayout = <K extends keyof StructureLayout>(part: K, value: NonNullable<StructureLayout[K]>, last: string) => {
    const current = userSetting(layoutKey);
    setUserSetting(layoutKey, { ...(current && typeof current === 'object' ? current : {}), [part]: value });
    setUserSetting(last, value);
  };
  const setHidden = (value: string[]) => setLayout('hidden', value, 'structure.hiddenColumns');
  const setCollapsedGroups = (value: string[]) => setLayout('collapsedGroups', value, 'structure.collapsedGroups');
  const setWidths = (value: Record<string, number>) => setLayout('widths', value, 'structure.widths');

  const setEditing = (on: boolean) => {
    editingByCode.set(code, on);
    setEditingState(on);
    setNotice('');
  };
  // Niezapisane zmiany drzewa (np. po powrocie na zakładkę) – zawsze w trybie edycji.
  useEffect(() => {
    if ((draft.changes > 0 || pending.size > 0) && !editing) setEditing(true);
  }, [draft.changes, pending.size]); // eslint-disable-line react-hooks/exhaustive-deps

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
    () => (view ? composeRows(view.rows, tree, draft.original ?? view.nodes, editing, view.candidates ?? [], draft.tasks) : []),
    [view, tree, draft.original, editing, draft.tasks],
  );
  // Kolumny: ukryte przez użytkownika pominięte; w trybie edycji element CES węzła – edytowalny (drzewo robocze).
  const columns = useMemo<StructureColumn[]>(
    () => (view ? view.columns.filter((c) => !KIND_CAM_KEYS.has(c.key) && (c.key === 'Name' || !hidden.includes(c.key))).map((c) => (editing && c.key === 'WbsElement' ? { ...c, editor: 'text' } : c)) : []),
    [view, hidden, editing],
  );
  const candidates = useMemo(() => {
    const inTree = new Set((tree ?? []).map((n) => n.wbsElement?.toUpperCase()));
    return (view?.candidates ?? []).filter((c) => !inTree.has(c.wbsElement.toUpperCase()));
  }, [view, tree]);
  // Kontrola zadań na ekranie (wagi = 100, % Complete, daty w zakresie rodzica – wiersz z bazy; nowy węzeł – bez kontroli dat).
  const serverRows = useMemo(() => new Map((view?.rows ?? []).map((r) => [r.row.id, r.row])), [view]);
  const local = useMemo(() => {
    if (!tree) return [];
    const p1sRows = new Map([...serverRows.values()].filter((r) => r.kind === 'p1s' && r.p1s).map((r) => [r.p1s!.trim().toUpperCase(), r]));
    const parent = (t: { parentKey: number | null; parentP1s: string | null }) => {
      const row = t.parentKey != null ? serverRows.get(`po:${t.parentKey}`) : p1sRows.get((t.parentP1s ?? '').trim().toUpperCase());
      const name = t.parentKey != null ? (tree.find((n) => n.key === t.parentKey)?.name ?? row?.name) : row?.name;
      return row ? { name: name ?? row.name, range: parentRange(serverRows, row) } : name ? { name, range: { start: null, finish: null } } : null;
    };
    return [...localIssues(tree), ...taskIssues(draft.tasks, parent)];
  }, [tree, draft.tasks, serverRows]);

  // Kontrola nakładki w C# po zmianach drzewa (element w nakładce innego programu itd.).
  useEffect(() => {
    if (!tree || draft.changes === 0) return setIssues([]);
    const t = setTimeout(() => bridge().call('Projects.ValidateObjectives', { code, nodes: [...tree], tasks: [...draft.tasks] }).then(setIssues).catch(() => undefined), 700);
    return () => clearTimeout(t);
  }, [code, tree, draft.tasks, draft.changes]);

  const record = (action: Action) => {
    setHistory((h) => [...h, action].slice(-200));
    setFuture([]);
  };
  const applyTree = (next: typeof tree) => {
    if (!next || next === tree) return;
    draft.apply(next);
    record({ kind: 'tree' });
  };
  /** Zmiana zadań – wersja robocza drzewa (cofanie razem ze zmianami drzewa, zapis – „Zapisz strukturę”). */
  const applyTasks = (next: typeof draft.tasks) => {
    if (next === draft.tasks) return;
    draft.applyTasks(next);
    record({ kind: 'tree' });
  };
  /** „+ Zadanie” pod wierszem (węzeł nakładki albo wiersz P1S) – od razu edycja nazwy; pierwsze zadanie – waga 100. */
  const addTaskUnder = (row: GridRow) => {
    const parent = parentOf(row.row, row.node?.key ?? null);
    if (!parent) return;
    const result = addTask(draft.tasks, parent);
    applyTasks(result.tasks);
    setExpanded({ ...(expanded === true ? {} : expanded), [row.id]: true });
    setEditRequest({ rowId: taskRowId(result.key), column: 'Name', seq: Date.now() });
    setNotice(`Dodano zadanie pod „${row.row.name}” – wpisz nazwę; suma wag zadań pod wierszem musi wynosić 100.`);
  };

  // ---------- komórki: zmiany niezapisane (zapis – „Zapisz strukturę”) ----------
  const setPending = (next: PendingCells) => {
    pendingByCode.set(code, next);
    setPendingState(next);
  };
  const cellStates = useMemo(() => {
    const states = new Map<string, CellState>();
    for (const [key, c] of pending) states.set(key, { value: c.value, state: cellErrors.has(key) ? 'error' : saving ? 'saving' : 'pending', message: cellErrors.get(key) });
    return states;
  }, [pending, cellErrors, saving]);

  const stage = (changes: CellChange[], log = true) => {
    if (changes.length === 0) return;
    setPending(stageCells(pendingByCode.get(code) ?? pending, changes.map((c) => ({ rowId: c.row.id, column: c.column.key, value: c.value, previous: c.previous }))));
    setCellErrors((errors) => {
      if (!changes.some((c) => errors.has(cellKey(c.row.id, c.column.key)))) return errors;
      const next = new Map(errors);
      for (const c of changes) next.delete(cellKey(c.row.id, c.column.key));
      return next;
    });
    if (log) record({ kind: 'cells', changes });
  };

  /** Zapis komórek jedną paczką; odrzucone zostają w zmianach niezapisanych z powodem. true – wszystkie zapisane. */
  const saveCells = async (): Promise<boolean> => {
    const batch = pendingByCode.get(code) ?? pending;
    if (batch.size === 0) return true;
    try {
      const result = await bridge().call('Projects.SaveStructureCells', { code, edits: pendingEdits(batch) }, { timeoutMs: 120_000 });
      const failed = new Map(result.results.filter((r) => !r.saved).map((r) => [r.id, r.message]));
      const left = new Map([...batch].filter(([, c]) => failed.has(c.rowId)));
      // Zapisane wypadają (chyba że w międzyczasie zmienione ponownie).
      const rest = new Map(pendingByCode.get(code) ?? batch);
      for (const [key, c] of batch) if (!failed.has(c.rowId) && rest.get(key)?.value === c.value) rest.delete(key);
      setPending(rest);
      setCellErrors(new Map([...left].map(([key, c]) => [key, failed.get(c.rowId) ?? ''])));
      setView(result.view);
      const ok = result.results.filter((r) => r.saved);
      setNotice(failed.size > 0 ? `Nie zapisano (${failed.size}): ${[...failed.values()].slice(0, 2).join(' · ')}` : ok.length > 1 ? `Zapisano wierszy: ${ok.length}.` : (ok[0]?.message ?? ''));
      if (failed.size > 0) notify({ tone: 'warning', title: `Nie zapisano ${plural(failed.size, 'wiersza', 'wierszy', 'wierszy')}`, message: 'Komórki z powodem (najedź) zostały w zmianach – popraw albo odrzuć.' });
      return failed.size === 0;
    } catch (error) {
      notifyError('Zapis komórek nie powiódł się', error);
      return false;
    }
  };

  /** Zmiany z tabeli: nazwa, element CES i P1S węzła nakładki – drzewo robocze; pozostałe komórki – zmiany niezapisane (odznaczenie WP z budżetem – potwierdzenie). */
  const onChange = (changes: CellChange[]) => {
    if (!tree || !editing) return;
    let next = tree;
    let nextTasks = draft.tasks;
    const cells: CellChange[] = [];
    for (const c of changes) {
      const key = c.column.key;
      if (c.row.task) {
        // Wiersz zadania – zmiana w wersji roboczej zadań (bez zapisu komórek do słowników).
        const patch = taskPatch(key, c.value);
        if (patch) nextTasks = updateTask(nextTasks, c.row.task.key, patch);
      } else if (c.row.node && (key === 'Name' || key === 'P1s' || key === 'WbsElement')) {
        const v = c.value.trim();
        if ((key === 'Name' || key === 'WbsElement') && !v) continue;
        if (key === 'WbsElement' && next.some((n) => n.key !== c.row.node!.key && n.wbsElement?.toUpperCase() === v.toUpperCase())) {
          setNotice(`Element CES ${v} już jest w nakładce.`);
          continue;
        }
        next = updateNode(next, c.row.node.key, key === 'Name' ? { name: v } : key === 'WbsElement' ? { wbsElement: v } : { legacyWbs: v || null });
      } else if (!c.row.pending && !c.row.candidate) {
        // Dwa niezapisane WP na jednej ścieżce drzewa – serwer widzi tylko stan z bazy, więc kontrola tutaj.
        const conflict = c.column.key === 'Wp' && c.value === 'true' ? wpConflict(rows, c.row.id, stageCells(pendingByCode.get(code) ?? pending, cells.map((x) => ({ rowId: x.row.id, column: x.column.key, value: x.value, previous: x.previous })))) : undefined;
        if (conflict) setNotice(`Nie zaznaczono WP w „${c.row.row.name}” – na ścieżce drzewa jest WP „${conflict}” (jeden WP na ścieżce).`);
        else cells.push(c);
      }
    }
    applyTree(next);
    applyTasks(nextTasks);
    const risky = cells.filter((c) => c.column.key === 'Wp' && c.value === 'false' && (c.row.row['bac'] || c.row.row['bacHours'] || c.row.row['start']));
    if (risky.length > 0) setConfirmWp(cells);
    else stage(cells);
  };

  const undo = () => {
    const last = history[history.length - 1];
    if (!last) return;
    setHistory((h) => h.slice(0, -1));
    setFuture((f) => [last, ...f]);
    if (last.kind === 'tree') draft.undo();
    else stage(last.changes.map((c) => ({ ...c, value: c.previous, previous: c.value })), false);
  };
  const redo = () => {
    const next = future[0];
    if (!next) return;
    setFuture((f) => f.slice(1));
    setHistory((h) => [...h, next]);
    if (next.kind === 'tree') draft.redo();
    else stage(next.changes, false);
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
  /** Nowe elementy PSP z ACTUALS → elementy CES pod węzłem rodzica (nazwa = CO object name z ACTUALS, bez niej – element; do zmiany), zapis – „Zapisz strukturę”. */
  const addCandidates = (list: NewElementCandidate[]) => {
    if (!tree || list.length === 0) return;
    let next: Tree = tree;
    for (const c of list) {
      if (next.some((n) => n.wbsElement?.toUpperCase() === c.wbsElement.toUpperCase())) continue;
      next = addNode(next, { ...virtualNode(newKey(next), c.parentKey, c.name?.trim() || c.wbsElement), isVirtual: false, wbsElement: c.wbsElement, projectDefinition: c.wbsElement.split('.')[0] ?? null, legacyWbs: null }, Number.MAX_SAFE_INTEGER);
    }
    applyTree(next);
    setNotice(`Dodano ${plural(list.length, 'nowy element', 'nowe elementy', 'nowych elementów')} z ACTUALS – zmień nazwy, zapisz strukturę.`);
  };
  const moveTo = (direction: -1 | 1 | 'first' | 'last', keys = sel) => tree && applyTree(shift(tree, keys, direction));

  // ---------- pliki (okna otwiera C#) ----------
  const runFile = async (label: string, fn: () => Promise<void>, needsSaved = false) => {
    // Zapis z pliku i import czytają tabelę z bazy – niezapisane komórki najpierw zapisz albo odrzuć.
    if (needsSaved && pending.size > 0)
      return notify({ tone: 'warning', title: `${label} – najpierw zapisz zmiany`, message: `${plural(pending.size, 'niezapisana komórka', 'niezapisane komórki', 'niezapisanych komórek')} – „Zapisz strukturę” albo „Odrzuć”.` });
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
    }, true);
  const applyStructureFile = () =>
    runFile('Zapis struktury z pliku', async () => {
      const r = await bridge().call('Projects.ApplyStructureFile', { code, token: fileSummary!.token! }, { timeoutMs: 10 * 60_000 });
      setView(r.view);
      setFileSummary(null);
      const failed = r.results.filter((x) => !x.saved);
      notify({ tone: failed.length ? 'warning' : 'ok', title: 'Zapisano strukturę z pliku', message: failed.length ? `Nie zapisano (${failed.length}): ${failed.slice(0, 2).map((f) => f.message).join(' · ')}` : `Zapisano wierszy: ${r.results.length}.` });
    }, true);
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
    }, true);
  // „Zmiany ACWP” – ekran /projects/<kod>/acwp z zakresem komórki (rodzaj kolumny, elementy WBS wiersza z poddrzewem).
  const [camRow, setCamRow] = useState<string | null>(null);
  const showAcwp = (row: GridRow, column: string) =>
    runFile('Zmiany ACWP', async () => {
      const scope = await bridge().call('Projects.AcwpScope', { code, rowId: row.id, column });
      setAcwpEntry(code, { ...scope, from: 'structure' });
      navigate(`/projects/${encodeURIComponent(code)}/acwp`);
    });

  /** Komórki jedną paczką, potem zmiany drzewa. true – wszystko zapisane. */
  const saveStructure = async (): Promise<boolean> => {
    if (!tree) return false;
    setSaving(true);
    setConflict(null);
    try {
      const cellsSaved = await saveCells();
      if (draft.changes === 0) return cellsSaved;
      const result = await bridge().call('Projects.SaveObjectives', { code, nodes: [...tree], tasks: [...draft.tasks] }, { timeoutMs: 120_000 });
      setIssues(result.issues);
      if (result.saved) {
        notify({ tone: 'ok', title: 'Zapisano strukturę', message: `węzły i zadania – nowe: ${result.added}, zmienione: ${result.updated}, usunięte: ${result.removed}` });
        setHistory((h) => h.filter((a) => a.kind !== 'tree'));
        setFuture([]);
        await draft.reset();
        await load();
        return cellsSaved;
      }
      if (result.conflict) setConflict(result.conflict);
      else notify({ tone: 'error', title: 'Nie zapisano struktury – popraw błędy', message: result.issues.filter((i) => i.level === 'error').map((i) => `${i.element ?? ''} ${i.message}`).slice(0, 3).join(' · ') });
      return false;
    } catch (error) {
      notifyError('Zapis struktury nie powiódł się', error);
      return false;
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
  const failed_cells = cellErrors.size;
  const changes = draft.changes + pending.size;
  const allNodes = (to: boolean) => setExpanded(to ? true : {});
  const openElement = (parentKey: number | null) => setElementParent(parentKey);
  const wpColumn = view.columns.find((c) => c.key === 'Wp');

  const finishEditing = () => (changes > 0 ? setLeaveOpen(true) : setEditing(false));
  const discard = () => {
    setHistory([]);
    setFuture([]);
    setPending(new Map());
    setCellErrors(new Map());
    setConflict(null);
    void draft.reset();
  };
  const changesLabel = [
    pending.size > 0 && plural(pending.size, 'komórka', 'komórki', 'komórek'),
    draft.changes > 0 && `struktura: ${plural(draft.changes, 'zmiana', 'zmiany', 'zmian')}`,
  ].filter(Boolean).join(' · ');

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
    if (row.task) {
      const task = row.task;
      return [
        { label: 'Zmień nazwę zadania', icon: 'file', shortcut: 'F2', onSelect: () => setEditRequest({ rowId: row.id, column: 'Name', seq: Date.now() }) },
        { label: 'Usuń zadanie', icon: 'x', danger: true, onSelect: () => applyTasks(removeTasks(draft.tasks, [task.key])) },
        { separator: true },
        ...view_items,
      ];
    }
    const items: MenuItem[] = [];
    if (parentOf(row.row, row.node?.key ?? null)) items.push({ label: '+ Zadanie', icon: 'checklist', onSelect: () => addTaskUnder(row) });
    if (wpColumn && !row.pending) {
      const canWp = row.editable.includes('Wp');
      const wpCell = pending.get(cellKey(row.id, 'Wp'));
      const hasWp = wpCell ? wpCell.value === 'true' : row.row.wp != null;
      items.push({
        label: hasWp ? `Odznacz WP ${row.row.wp ?? ''}`.trim() : 'Zaznacz jako WP',
        icon: 'check',
        shortcut: 'Spacja',
        disabled: !canWp,
        hint: wpBlocked(row.row),
        onSelect: () => onChange([{ row, column: wpColumn, value: hasWp ? 'false' : 'true', previous: hasWp ? 'true' : 'false' }]),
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
    .filter((c) => c.key !== 'Name' && !KIND_CAM_KEYS.has(c.key))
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

  const singleRow = single ? { id: `po:${single.key}`, row: { ...(serverRows.get(`po:${single.key}`) ?? { kind: 'objective', name: single.name }) }, node: single } as GridRow : null;
  const addItems: MenuItem[] = [
    { label: 'Węzeł wirtualny', icon: 'folder', shortcut: 'Insert', onSelect: addVirtual },
    {
      label: single ? `Zadanie pod „${single.name}”` : 'Zadanie (zaznacz węzeł)',
      icon: 'checklist',
      disabled: !singleRow,
      hint: 'Zaznacz jeden węzeł; pod wierszem P1S – prawy przycisk myszy → „+ Zadanie”.',
      onSelect: () => singleRow && addTaskUnder(singleRow),
    },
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
          {busy ? `${busy}…` : saving ? 'Zapisywanie…' : failed_cells > 0 ? `${plural(failed_cells, 'komórki', 'komórek', 'komórek')} nie zapisano – najedź, aby zobaczyć powód` : notice}
        </span>
        {changes > 0 ? (
          <>
            <StatusBadge tone="warning" label={`Niezapisane: ${changesLabel}`} />
            {errors > 0 && <StatusBadge tone="error" label={plural(errors, 'błąd', 'błędy', 'błędów')} title={[...local.map((l) => l.message), ...issues.map((i) => `${i.element ?? ''}: ${i.message}`)].join('\n')} />}
            <Button size="sm" onClick={() => setDiscardOpen(true)}>Odrzuć</Button>
            <Button size="sm" variant="primary" icon="check" onClick={saveStructure} busy={saving} disabled={local.length > 0}>Zapisz strukturę</Button>
          </>
        ) : (
          <span className="muted">{editing ? 'Zmiany komórek i drzewa – „Zapisz strukturę”' : 'Podgląd – zmiany w trybie edycji'}</span>
        )}
      </div>

      {conflict && (
        <Alert
          tone="error"
          title="Nie zapisano – struktura została w międzyczasie zapisana"
          action={<Button onClick={() => void draft.reset().then(() => { setConflict(null); setHistory((h) => h.filter((x) => x.kind !== 'tree')); setFuture([]); return load(); })}>Wczytaj aktualną</Button>}
        >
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
        camColumns={view.columns.filter((c) => KIND_CAM_KEYS.has(c.key))}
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
        onCellAction={(row, column) => (column.key === 'CamEstimate' ? setCamRow(row.id) : void showAcwp(row, column.key))}
        editRequest={editRequest}
      />
      {camRow && <StructureCamDialog code={code} rowId={camRow} onClose={() => setCamRow(null)} />}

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
            <Button variant="danger" onClick={() => { stage(confirmWp!); setConfirmWp(null); }}>Odznacz WP</Button>
          </>
        }
      >
        Po zapisaniu struktury odznaczenie WP usunie jego przypisanie (CAM, Cost Category, MPK) oraz budżet i daty z „Harmonogram i budżet”. Do zapisu Ctrl+Z albo „Odrzuć” przywraca znacznik bez strat.
      </Modal>
      <Modal
        open={discardOpen}
        title="Odrzucić niezapisane zmiany?"
        onClose={() => setDiscardOpen(false)}
        footer={
          <>
            <Button onClick={() => setDiscardOpen(false)}>Anuluj</Button>
            <Button variant="danger" onClick={() => { setDiscardOpen(false); discard(); }}>Odrzuć {changes}</Button>
          </>
        }
      >
        Niezapisane: {changesLabel}. Struktura i komórki (WP, CAM, budżet…) wrócą do wersji zapisanej w bazie.
      </Modal>
      <Modal
        open={leaveOpen}
        title="Zakończyć edycję?"
        onClose={() => setLeaveOpen(false)}
        footer={
          <>
            <Button onClick={() => setLeaveOpen(false)}>Zostań w edycji</Button>
            <Button variant="danger" onClick={() => { setLeaveOpen(false); discard(); setEditing(false); }}>Odrzuć zmiany</Button>
            <Button variant="primary" icon="check" disabled={local.length > 0} onClick={() => { setLeaveOpen(false); void saveStructure().then((ok) => ok && setEditing(false)); }}>Zapisz strukturę</Button>
          </>
        }
      >
        Niezapisane: {changesLabel}. Zapisz je albo odrzuć.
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
