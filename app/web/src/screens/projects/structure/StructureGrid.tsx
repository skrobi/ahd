import {
  flexRender,
  getCoreRowModel,
  getExpandedRowModel,
  getFilteredRowModel,
  useReactTable,
  type ColumnDef,
  type ExpandedState,
  type Row,
} from '@tanstack/react-table';
import { useVirtualizer } from '@tanstack/react-virtual';
import { createPortal } from 'react-dom';
import { Fragment, useEffect, useLayoutEffect, useMemo, useRef, useState, type ClipboardEvent, type KeyboardEvent as ReactKeyboardEvent, type PointerEvent as ReactPointerEvent } from 'react';
import type { LookupOption, StructureColumn, StructureGroup } from '../../../bridge/contracts/structure';
import { Icon } from '../../../ui/icons';
import { normalizeText } from '../../../ui/table';
import type { DropPosition } from '../objectives/tree';
import { CamDialog } from './dialogs';
import { ACWP_COLUMNS, camSummary, display, parseCheck, parseDate, parseNumber, parseTsv, rawValue, toTsv, treeGuides, nodeRole, wpBlocked, type GridRow } from './model';

export const ROW_HEIGHT = 30;
const HEADER_HEIGHT = 60;

/** Zmiana komórki zgłaszana przez tabelę: wiersz, kolumna, nowa i poprzednia wartość. */
export type CellChange = { row: GridRow; column: StructureColumn; value: string; previous: string };
/** Stan komórki: zmieniona w trybie edycji, niezapisana (zapis – „Zapisz strukturę”), zapisywana albo z błędem (powód w podpowiedzi). */
export type CellState = { value: string; state: 'pending' | 'saving' | 'error'; message?: string };
/** Menu kontekstowe (PPM) komórki: miejsce, wiersz, kolumna i węzły nakładki zaznaczenia (po kliknięciu). */
export type GridMenu = { x: number; y: number; row: GridRow; column: StructureColumn; nodes: number[]; rows: GridRow[] };
const READ_ONLY = 'Podgląd – zmiany wprowadza się w trybie edycji („Edytuj strukturę”).';

type Props = {
  rows: GridRow[];
  columns: StructureColumn[];
  groups: StructureGroup[];
  lookups: Record<'cam' | 'category' | 'mpk', LookupOption[]>;
  /** Kolumny CAM per rodzaj kosztu (CAM Hours, CAM Materials, CAM Other) – bez miejsca w tabeli, w komórce i oknie CAM. */
  camColumns: StructureColumn[];
  collapsedGroups: string[];
  onToggleGroup: (group: string) => void;
  widths: Record<string, number>;
  onWidths: (widths: Record<string, number>) => void;
  search: string;
  cellStates: Map<string, CellState>;
  expanded: ExpandedState;
  onExpanded: (expanded: ExpandedState) => void;
  onChange: (changes: CellChange[]) => void;
  onSelectionNodes: (keys: number[]) => void;
  onDrop: (keys: number[], drop: DropPosition) => void;
  canDrop: (keys: number[], parentKey: number | null) => boolean;
  onNotice: (text: string) => void;
  /** Podgląd: bez edycji komórek, wklejania, przeciągania. */
  readOnly: boolean;
  onContextMenu: (menu: GridMenu) => void;
  /** Dwuklik w komórce tylko do odczytu z akcją (kolumny ACWP – „Zmiany ACWP”). */
  onCellAction: (row: GridRow, column: StructureColumn) => void;
  /** Żądanie edycji komórki (nowy węzeł – nazwa, „Zmień nazwę” z PPM); seq – kolejne żądanie. */
  editRequest: { rowId: string; column: string; seq: number } | null;
};

type Cell = { r: number; c: number };
const cellKey = (rowId: string, col: string) => `${rowId}|${col}`;

/**
 * Tabela struktury programu: drzewo wierszy (nakładka z rozwinięciem P1S) i kolumny w zwijanych grupach jak dotychczasowa
 * tabela WPF. Obsługa jak w Excelu: strzałki, Shift – zakres, Enter / F2 / pisanie – edycja, Tab, Esc, Delete – wyczyść,
 * Ctrl+C / Ctrl+V (TSV), Ctrl+D – wypełnij w dół, Alt+→ / Alt+← – rozwiń / zwiń. Wiersze nakładki można przeciągać (uchwyt
 * przy nazwie): górna / dolna część wiersza – przed / za, środek – do środka węzła.
 */
export function StructureGrid(props: Props) {
  const { rows, columns, groups, lookups, collapsedGroups, widths, search, cellStates } = props;
  const scroller = useRef<HTMLDivElement>(null);
  const [active, setActive] = useState<Cell>({ r: 0, c: 0 });
  const [anchor, setAnchor] = useState<Cell>({ r: 0, c: 0 });
  const [editing, setEditing] = useState<{ cell: Cell; value: string; error?: string } | null>(null);
  const [camEdit, setCamEdit] = useState<GridRow | null>(null);
  const [drag, setDrag] = useState<{ keys: number[]; target: { index: number; kind: 'before' | 'after' | 'inside' | 'root-end' } | null } | null>(null);

  // Zwinięta grupa kolumn – widać tylko jej pierwszą kolumnę (nagłówek grupy zostaje).
  const visibility = useMemo(() => {
    const v: Record<string, boolean> = {};
    for (const g of groups) {
      if (!collapsedGroups.includes(g.name)) continue;
      columns.filter((c) => c.group === g.name).forEach((c, i) => (v[c.key] = i === 0));
    }
    return v;
  }, [groups, columns, collapsedGroups]);

  const columnDefs = useMemo<ColumnDef<GridRow>[]>(
    () =>
      groups.map((g) => ({
        id: `group:${g.name}`,
        header: g.name,
        columns: columns
          .filter((c) => c.group === g.name)
          .map<ColumnDef<GridRow>>((c) => ({
            id: c.key,
            header: c.header,
            size: widths[c.key] ?? c.width,
            minSize: 50,
            accessorFn: (r) => display(r.row, c),
            meta: c,
          })),
      })),
    [groups, columns, widths],
  );

  const [sizing, setSizing] = useState<Record<string, number>>({});
  const table = useReactTable({
    data: rows,
    columns: columnDefs,
    getRowId: (r) => r.id,
    getSubRows: (r) => r.subRows,
    state: { expanded: props.expanded, columnVisibility: visibility, globalFilter: search, columnSizing: sizing },
    onExpandedChange: (u) => props.onExpanded(typeof u === 'function' ? u(props.expanded) : u),
    onColumnSizingChange: (u) => setSizing((s) => (typeof u === 'function' ? u(s) : u)),
    columnResizeMode: 'onChange',
    getCoreRowModel: getCoreRowModel(),
    getExpandedRowModel: getExpandedRowModel(),
    getFilteredRowModel: getFilteredRowModel(),
    filterFromLeafRows: true,
    globalFilterFn: (row, _id, term: string) =>
      normalizeText(`${row.original.row.name} ${row.original.row.wbsElement ?? ''} ${row.original.row.p1s ?? ''} ${row.original.row.wp ?? ''} ${row.original.row.cam ?? ''}`).includes(
        normalizeText(term),
      ),
    getColumnCanGlobalFilter: () => true,
  });
  // Szerokość zmieniona przeciągnięciem – zapamiętana dla użytkownika po puszczeniu.
  const resizing = table.getState().columnSizingInfo.isResizingColumn;
  useEffect(() => {
    if (!resizing && Object.keys(sizing).length > 0) {
      props.onWidths({ ...widths, ...sizing });
      setSizing({});
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [resizing]);

  const visibleRows = table.getRowModel().rows;
  const guides = useMemo(() => treeGuides(visibleRows.map((r) => r.depth)), [visibleRows]);
  const leaves = table.getVisibleLeafColumns();
  const meta = (i: number) => leaves[i]!.columnDef.meta as StructureColumn;
  const totalWidth = leaves.reduce((s, c) => s + c.getSize(), 0);

  const virtualizer = useVirtualizer({ count: visibleRows.length, getScrollElement: () => scroller.current, estimateSize: () => ROW_HEIGHT, overscan: 12 });

  // Zakres zaznaczenia (prostokąt) i węzły nakładki w nim – dla poleceń drzewa.
  const range = useMemo(
    () => ({ r1: Math.min(active.r, anchor.r), r2: Math.max(active.r, anchor.r), c1: Math.min(active.c, anchor.c), c2: Math.max(active.c, anchor.c) }),
    [active, anchor],
  );
  const selectedNodes = useMemo(() => {
    const keys: number[] = [];
    for (let r = range.r1; r <= range.r2; r++) {
      const node = visibleRows[r]?.original.node;
      if (node) keys.push(node.key);
    }
    return keys;
  }, [range, visibleRows]);
  useEffect(() => props.onSelectionNodes(selectedNodes), [selectedNodes]); // eslint-disable-line react-hooks/exhaustive-deps

  const clampCell = (cell: Cell): Cell => ({ r: Math.max(0, Math.min(visibleRows.length - 1, cell.r)), c: Math.max(0, Math.min(leaves.length - 1, cell.c)) });
  const focusGrid = () => scroller.current?.focus({ preventScroll: true });
  const goTo = (cell: Cell, extend = false) => {
    const next = clampCell(cell);
    setActive(next);
    if (!extend) setAnchor(next);
    virtualizer.scrollToIndex(next.r, { align: 'auto' });
    // przewinięcie w poziomie do kolumny (pierwsza kolumna jest przyklejona)
    const el = scroller.current;
    if (el) {
      const left = leaves.slice(0, next.c).reduce((s, c) => s + c.getSize(), 0);
      const width = leaves[next.c]?.getSize() ?? 0;
      const frozen = leaves[0]?.getSize() ?? 0;
      if (next.c > 0 && left < el.scrollLeft + frozen) el.scrollLeft = left - frozen;
      else if (left + width > el.scrollLeft + el.clientWidth) el.scrollLeft = left + width - el.clientWidth;
    }
  };

  const canEdit = (r: number, c: number) => {
    const row = visibleRows[r]?.original;
    const col = meta(c);
    return !props.readOnly && !!row && !!col.editor && row.editable.includes(col.key);
  };

  /** Wartość wpisana / wklejona → wartość do zapisu; null – niepoprawna dla kolumny. */
  const parse = (col: StructureColumn, text: string): string | null => {
    switch (col.editor) {
      case 'number':
        return parseNumber(text);
      case 'date':
        return parseDate(text);
      case 'check':
        return parseCheck(text);
      case 'cam':
      case 'category':
      case 'mpk': {
        const t = text.trim();
        if (t === '') return '';
        const options = lookups[col.editor];
        const hit = options.find((o) => o.value.toLowerCase() === t.toLowerCase() || o.label.toLowerCase() === t.toLowerCase());
        return hit ? hit.value : null;
      }
      default:
        return text.trim();
    }
  };

  /** Wartość komórki z uwzględnieniem zmiany niezapisanej (tryb edycji). */
  const current = (row: GridRow, col: StructureColumn) => cellStates.get(cellKey(row.id, col.key))?.value ?? rawValue(row.row, col);
  const camColumn = columns.find((c) => c.key === 'Cam');
  const wpColumn = columns.find((c) => c.key === 'Wp');
  const camLabel = (value: string) => lookups.cam.find((o) => o.value === value)?.label ?? value;
  /** Komórka CAM: CAM główny i CAM-owie rodzajów kosztu po przecinku. */
  const camCell = (row: GridRow) =>
    camColumn ? camSummary(current(row, camColumn), props.camColumns.map((c) => current(row, c)), camLabel) : '';
  /** „Zapisz” w oknie CAM WP – zmiany kolumn CAM (niezapisane do „Zapisz strukturę”, jak edycja komórek). */
  const saveCams = (row: GridRow, values: Record<string, string>) => {
    const changes: CellChange[] = [];
    for (const col of [camColumn!, ...props.camColumns]) {
      const value = values[col.key] ?? '';
      const previous = current(row, col);
      if (value !== previous && row.editable.includes(col.key)) changes.push({ row, column: col, value, previous });
    }
    if (changes.length) props.onChange(changes);
    setCamEdit(null);
    focusGrid();
  };
  const change = (cells: Array<{ r: number; c: number; text: string }>, parsed = false) => {
    if (props.readOnly) return props.onNotice(READ_ONLY);
    const changes: CellChange[] = [];
    let skipped = 0;
    let invalid = 0;
    for (const { r, c, text } of cells) {
      if (!canEdit(r, c)) {
        skipped++;
        continue;
      }
      const col = meta(c);
      const value = parsed ? text : parse(col, text);
      if (value === null) {
        invalid++;
        continue;
      }
      const row = visibleRows[r]!.original;
      const previous = current(row, col);
      if (value === previous) continue;
      changes.push({ row, column: col, value, previous });
    }
    if (changes.length) props.onChange(changes);
    if (skipped || invalid)
      props.onNotice(
        [skipped && `pominięto ${skipped} komórek tylko do odczytu`, invalid && `${invalid} wartości niepoprawnych dla kolumny (liczba, data RRRR-MM-DD, pozycja z listy)`]
          .filter(Boolean)
          .join('; '),
      );
  };

  const startEdit = (cell: Cell, initial?: string) => {
    if (!canEdit(cell.r, cell.c)) {
      const data = visibleRows[cell.r]?.original;
      const col = meta(cell.c);
      if (data && ACWP_COLUMNS.includes(col.key) && !data.candidate && !data.task) return props.onCellAction(data, col);
      if (data && col.key === 'CamEstimate' && data.row.wp && data.row.camEntered) return props.onCellAction(data, col);
      if (props.readOnly) return props.onNotice(READ_ONLY);
      const blocked = data && ['Wp', 'Cam', 'CostCategory', 'Mpk', 'CamHours', 'CamMaterials', 'CamMaterialOverhead', 'CamOther'].includes(col.key) ? wpBlocked(data.row) : undefined;
      props.onNotice(
        data?.candidate ? 'Nowy element z ACTUALS – dodaj go do struktury (PPM → „Dodaj do struktury”).'
        : data?.task ? 'Zadanie (Task) – zmienia się nazwę, wagę, % Complete i daty; bez WP, CAM i budżetu.'
        : blocked ?? (col.editor ? 'Tej komórki nie można zmienić w tym wierszu (np. budżet – wiersz z WP).' : 'Kolumna tylko do odczytu – wartość z danych (PZLPROD, ACTUALS) albo wyliczona.'),
      );
      return;
    }
    const col = meta(cell.c);
    const row = visibleRows[cell.r]!.original;
    if (col.editor === 'check') {
      change([{ r: cell.r, c: cell.c, text: current(row, meta(cell.c)) === 'true' ? 'false' : 'true' }], true);
      return;
    }
    if (col.key === 'Cam') return setCamEdit(row);   // CAM główny i CAM-owie rodzajów kosztu – okno
    setEditing({ cell, value: initial ?? rawValue(row.row, col) });
  };

  const commitEdit = (move: 'down' | 'right' | 'none', picked?: string) => {
    if (!editing) return;
    const col = meta(editing.cell.c);
    const parsed = parse(col, picked ?? editing.value);
    if (parsed === null) {
      setEditing({ ...editing, error: col.editor === 'date' ? 'Data w formacie RRRR-MM-DD' : col.editor === 'number' ? 'Liczba, np. 1 234,5' : 'Wybierz pozycję z listy' });
      return;
    }
    change([{ ...editing.cell, text: parsed }], true);
    const at = editing.cell;
    setEditing(null);
    focusGrid();
    if (move === 'down') goTo({ r: at.r + 1, c: at.c });
    if (move === 'right') goTo({ r: at.r, c: at.c + 1 });
  };

  const onKeyDown = (e: ReactKeyboardEvent) => {
    if (editing || camEdit) return;
    const ctrl = e.ctrlKey || e.metaKey;
    const shift = e.shiftKey;
    const row = visibleRows[active.r];
    const key = e.key;
    const handled = () => e.preventDefault();
    if (e.altKey && (key === 'ArrowRight' || key === 'ArrowLeft') && row) {
      handled();
      if (row.getCanExpand()) row.toggleExpanded(key === 'ArrowRight');
      return;
    }
    if (e.altKey) return; // Alt+↑/↓ – kolejność węzłów (polecenia drzewa)
    if (key === 'Escape') {
      // Odznacz – zakres zaznaczenia do aktywnej komórki.
      if (range.r1 !== range.r2 || range.c1 !== range.c2) handled();
      setAnchor(active);
      return;
    }
    if (key === 'ContextMenu' || (shift && key === 'F10')) {
      handled();
      const el = scroller.current?.querySelector('.sg__td.is-active')?.getBoundingClientRect();
      if (row && el) openMenu(el.left + 8, el.bottom, active.r, active.c);
      return;
    }
    const page = Math.max(1, Math.floor((scroller.current?.clientHeight ?? 300) / ROW_HEIGHT) - 2);
    const moves: Record<string, Cell> = {
      ArrowDown: { r: active.r + 1, c: active.c },
      ArrowUp: { r: active.r - 1, c: active.c },
      ArrowRight: { r: active.r, c: active.c + 1 },
      ArrowLeft: { r: active.r, c: active.c - 1 },
      PageDown: { r: active.r + page, c: active.c },
      PageUp: { r: active.r - page, c: active.c },
      Home: { r: ctrl ? 0 : active.r, c: 0 },
      End: { r: ctrl ? visibleRows.length - 1 : active.r, c: leaves.length - 1 },
    };
    if (moves[key]) {
      handled();
      goTo(moves[key]!, shift);
    } else if (key === 'Tab') {
      handled();
      goTo({ r: active.r, c: active.c + (shift ? -1 : 1) });
    } else if (key === 'Enter' || key === 'F2') {
      handled();
      startEdit(active);
    } else if (key === ' ' && meta(active.c).editor === 'check') {
      handled();
      startEdit(active);
    } else if (key === 'Delete' || key === 'Backspace') {
      handled();
      const cells = [];
      for (let r = range.r1; r <= range.r2; r++) for (let c = range.c1; c <= range.c2; c++) if (meta(c).key !== 'Name') cells.push({ r, c, text: meta(c).editor === 'check' ? 'false' : '' });
      change(cells, true);
    } else if (ctrl && key.toLowerCase() === 'd') {
      handled();
      const cells = [];
      for (let c = range.c1; c <= range.c2; c++) {
        const top = visibleRows[range.r1]?.original;
        if (!top) continue;
        const value = rawValue(top.row, meta(c));
        for (let r = range.r1 + 1; r <= range.r2; r++) cells.push({ r, c, text: value });
      }
      change(cells);
    } else if (ctrl && key.toLowerCase() === 'a') {
      handled();
      setAnchor({ r: 0, c: 0 });
      setActive({ r: visibleRows.length - 1, c: leaves.length - 1 });
    } else if (!ctrl && key.length === 1 && canEdit(active.r, active.c) && meta(active.c).editor !== 'check') {
      handled();
      startEdit(active, key);
    }
  };

  const onCopy = (e: ClipboardEvent) => {
    if (editing) return;
    const cells: string[][] = [];
    for (let r = range.r1; r <= range.r2; r++) {
      const row = visibleRows[r]?.original;
      if (!row) continue;
      const line: string[] = [];
      for (let c = range.c1; c <= range.c2; c++) line.push(meta(c).editor === 'check' ? (row.row.wp ? 'WP' : '') : meta(c).editor ? rawValue(row.row, meta(c)) : display(row.row, meta(c)));
      cells.push(line);
    }
    e.clipboardData.setData('text/plain', toTsv(cells));
    e.preventDefault();
    props.onNotice(`Skopiowano ${cells.length} × ${range.c2 - range.c1 + 1} komórek.`);
  };

  const onPaste = (e: ClipboardEvent) => {
    if (editing) return;
    e.preventDefault();
    if (props.readOnly) return props.onNotice(READ_ONLY);
    const block = parseTsv(e.clipboardData.getData('text/plain'));
    if (block.length === 0) return;
    const cells: Array<{ r: number; c: number; text: string }> = [];
    // Jedna wartość i zaznaczony zakres – wklejenie do całego zakresu (jak w Excelu).
    if (block.length === 1 && block[0]!.length === 1 && (range.r2 > range.r1 || range.c2 > range.c1)) {
      for (let r = range.r1; r <= range.r2; r++) for (let c = range.c1; c <= range.c2; c++) cells.push({ r, c, text: block[0]![0]! });
    } else
      block.forEach((line, dr) => line.forEach((text, dc) => cells.push({ r: range.r1 + dr, c: range.c1 + dc, text })));
    change(cells.filter((x) => x.r < visibleRows.length && x.c < leaves.length));
  };

  // ---------- przeciąganie wierszy nakładki ----------
  const rowAt = (clientY: number) => {
    const el = scroller.current!;
    const y = clientY - el.getBoundingClientRect().top - HEADER_HEIGHT + el.scrollTop;
    const index = Math.floor(y / ROW_HEIGHT);
    const fraction = y / ROW_HEIGHT - index;
    return { index, fraction };
  };
  const startDrag = (e: ReactPointerEvent, r: number) => {
    const node = visibleRows[r]?.original.node;
    if (!node || props.readOnly) return;
    e.preventDefault();
    e.stopPropagation();
    const keys = selectedNodes.includes(node.key) ? selectedNodes : [node.key];
    if (!selectedNodes.includes(node.key)) {
      setActive({ r, c: 0 });
      setAnchor({ r, c: 0 });
    }
    setDrag({ keys, target: null });
    scroller.current?.setPointerCapture(e.pointerId);
  };
  const dropOf = (index: number, kind: 'before' | 'after' | 'inside' | 'root-end'): DropPosition | null => {
    if (kind === 'root-end') return { kind };
    const target = visibleRows[index]?.original;
    if (!target?.node) return null;
    return { kind, targetKey: target.node.key };
  };
  const parentOf = (drop: DropPosition): number | null => {
    if (drop.kind === 'root-end') return null;
    if (drop.kind === 'inside') return drop.targetKey;
    return visibleRows.find((r) => r.original.node?.key === drop.targetKey)?.original.node?.parentKey ?? null;
  };
  const onPointerMove = (e: ReactPointerEvent) => {
    if (!drag) return;
    const el = scroller.current!;
    const rect = el.getBoundingClientRect();
    if (e.clientY < rect.top + HEADER_HEIGHT + 24) el.scrollTop -= 12;
    else if (e.clientY > rect.bottom - 24) el.scrollTop += 12;
    const { index, fraction } = rowAt(e.clientY);
    // Pod ostatnim wierszem – strefa „na najwyższy poziom (na koniec)”.
    const kind = index >= visibleRows.length ? 'root-end' : fraction < 0.28 ? 'before' : fraction > 0.72 ? 'after' : 'inside';
    const drop = dropOf(index, kind);
    const ok = drop && !drag.keys.includes(drop.kind === 'root-end' ? -1 : drop.targetKey) && props.canDrop(drag.keys, parentOf(drop));
    setDrag({ ...drag, target: ok ? { index, kind } : null });
  };
  const onPointerUp = () => {
    if (!drag) return;
    const target = drag.target;
    setDrag(null);
    if (!target) return;
    const drop = dropOf(target.index, target.kind);
    if (drop) {
      props.onDrop(drag.keys, drop);
      if (target.kind === 'inside') visibleRows[target.index]?.toggleExpanded(true);
    }
  };

  // ---------- menu kontekstowe ----------
  const openMenu = (x: number, y: number, r: number, c: number) => {
    const inside = r >= range.r1 && r <= range.r2 && c >= range.c1 && c <= range.c2;
    if (!inside) goTo({ r, c });
    const rows: GridRow[] = [];
    if (inside) for (let i = range.r1; i <= range.r2; i++) rows.push(visibleRows[i]!.original);
    else rows.push(visibleRows[r]!.original);
    props.onContextMenu({ x, y, row: visibleRows[r]!.original, column: meta(c), rows, nodes: rows.flatMap((x) => (x.node ? [x.node.key] : [])) });
  };

  // Żądanie edycji komórki z zewnątrz (nowy węzeł – nazwa; „Zmień nazwę”).
  const handledRequest = useRef(0);
  useEffect(() => {
    const req = props.editRequest;
    if (!req || req.seq === handledRequest.current) return;
    const r = visibleRows.findIndex((x) => x.id === req.rowId);
    const c = leaves.findIndex((l) => l.id === req.column);
    if (r < 0 || c < 0) return;
    handledRequest.current = req.seq;
    goTo({ r, c });
    if (canEdit(r, c)) setEditing({ cell: { r, c }, value: rawValue(visibleRows[r]!.original.row, meta(c)) });
  });

  const headerGroups = table.getHeaderGroups();
  const frozen = leaves[0]?.getSize() ?? 300;
  const items = virtualizer.getVirtualItems();

  return (
    <div
      ref={scroller}
      className={`sg${drag ? ' is-dragging' : ''}${props.readOnly ? ' is-readonly' : ''}`}
      tabIndex={0}
      role="grid"
      aria-rowcount={visibleRows.length}
      aria-colcount={leaves.length}
      onKeyDown={onKeyDown}
      onCopy={onCopy}
      onPaste={onPaste}
      onPointerMove={onPointerMove}
      onPointerUp={onPointerUp}
    >
      <div className="sg__inner" style={{ width: totalWidth, height: HEADER_HEIGHT + virtualizer.getTotalSize() + (drag ? 2 * ROW_HEIGHT : 0) }}>
        <div className="sg__head" style={{ width: totalWidth }}>
          {headerGroups.map((hg, level) => (
            <div key={hg.id} className={`sg__head-row${level === 0 ? ' is-groups' : ''}`}>
              {hg.headers.map((h, i) => {
                if (level === 0) {
                  const name = String(h.column.columnDef.header);
                  const group = groups.find((g) => g.name === name);
                  const collapsed = collapsedGroups.includes(name);
                  const toggle = group && columns.filter((c) => c.group === name).length > 1;
                  const label = toggle ? (
                    <button type="button" onClick={() => props.onToggleGroup(name)} aria-expanded={!collapsed}>
                      <Icon name={collapsed ? 'next' : 'down'} /> {name}
                    </button>
                  ) : (
                    <span>{name}</span>
                  );
                  if (i > 0)
                    return (
                      <div key={h.id} className="sg__group" style={{ width: h.getSize() }} title={group?.description}>
                        {label}
                      </div>
                    );
                  // Pierwsza grupa: zamrożona jest tylko część nad kolumną nazwy, reszta przewija się z tabelą.
                  const frozen = h.subHeaders[0]?.getSize() ?? h.getSize();
                  return (
                    <Fragment key={h.id}>
                      <div className="sg__group is-frozen" style={{ width: frozen }} title={group?.description}>
                        {label}
                      </div>
                      {h.getSize() > frozen && <div className="sg__group" style={{ width: h.getSize() - frozen }} />}
                    </Fragment>
                  );
                }
                const col = h.column.columnDef.meta as StructureColumn;
                return (
                  <div
                    key={h.id}
                    className={['sg__th', i === 0 && 'is-frozen', col.right && 'is-right', col.editor && 'is-editable'].filter(Boolean).join(' ')}
                    style={{ width: h.getSize() }}
                    title={`${col.header} – ${col.description}${col.editor ? '' : ' (tylko do odczytu)'}`}
                  >
                    <span>{flexRender(h.column.columnDef.header, h.getContext())}</span>
                    <span className="sg__resize" onPointerDown={h.getResizeHandler()} onDoubleClick={() => h.column.resetSize()} />
                  </div>
                );
              })}
            </div>
          ))}
        </div>

        {items.map((item) => {
          const row = visibleRows[item.index]!;
          const r = item.index;
          const data = row.original;
          const inRows = r >= range.r1 && r <= range.r2;
          const tone = data.row.camTone;
          const dropHere = drag?.target?.index === r ? drag.target.kind : null;
          return (
            <div
              key={row.id}
              className={[
                'sg__row',
                data.row.kind === 'objective' && 'is-objective',
                data.row.isVirtual && 'is-virtual',
                data.row.isGreyed && 'is-greyed',
                data.pending && 'is-pending',
                data.candidate && 'is-candidate',
                tone && `tone-${tone}`,
                dropHere && `drop-${dropHere}`,
              ]
                .filter(Boolean)
                .join(' ')}
              style={{ transform: `translateY(${HEADER_HEIGHT + item.start}px)`, width: totalWidth }}
              role="row"
              aria-rowindex={r + 1}
            >
              {row.getVisibleCells().map((cell, c) => {
                const col = cell.column.columnDef.meta as StructureColumn;
                const selected = inRows && c >= range.c1 && c <= range.c2;
                const isActive = active.r === r && active.c === c;
                const state = cellStates.get(cellKey(data.id, col.key));
                const isEditing = editing && editing.cell.r === r && editing.cell.c === c;
                const editable = !props.readOnly && !!col.editor && data.editable.includes(col.key);
                const blocked = !props.readOnly && col.key === 'Wp' && !data.candidate && !editable ? wpBlocked(data.row) : undefined;
                const classes = [
                  'sg__td',
                  c === 0 && 'is-frozen',
                  col.right && 'is-right',
                  col.mono && 'mono',
                  selected && 'is-selected',
                  isActive && 'is-active',
                  editable && 'is-editable',
                  state && `is-${state.state}`,
                ]
                  .filter(Boolean)
                  .join(' ');
                return (
                  <div
                    key={cell.id}
                    className={classes}
                    style={{ width: cell.column.getSize() }}
                    role="gridcell"
                    data-col={col.key}
                    aria-selected={selected}
                    title={
                      state?.message ??
                      (col.key === 'Gaps' ? (data.row.gap ?? undefined)
                      : col.key === 'Name' ? (data.candidate ? `Nowy element PSP z ACTUALS (nie ma go w nakładce) – pod „${data.candidate.parentName}”. PPM → „Dodaj do struktury”.` : (data.row.note ?? data.row.name))
                      : col.key === 'Wp' ? (data.row.wp ? `WP ${data.row.wp}${data.row.wp.startsWith('V-') ? ' (numer wirtualny węzła)' : ''}` : blocked)
                      : ACWP_COLUMNS.includes(col.key) && !data.candidate && !data.task ? 'Dwuklik – „Zmiany ACWP”'
                      : col.key === 'CamEstimate' && data.row.camEntered ? `${data.row.camEstimate ?? ''}\nDwuklik – kto i co wprowadził` : undefined)
                    }
                    onPointerDown={(e) => {
                      if (e.button !== 0 || isEditing) return;
                      focusGrid();
                      if (e.shiftKey) setActive({ r, c });
                      else goTo({ r, c });
                    }}
                    onDoubleClick={() => startEdit({ r, c })}
                    onContextMenu={(e) => {
                      if (isEditing) return;
                      e.preventDefault();
                      focusGrid();
                      openMenu(e.clientX, e.clientY, r, c);
                    }}
                  >
                    {isEditing ? (
                      <CellEditor
                        column={col}
                        value={editing!.value}
                        error={editing!.error}
                        options={col.editor && col.editor in lookups ? lookups[col.editor as 'cam' | 'category' | 'mpk'] : []}
                        onChange={(value) => setEditing({ ...editing!, value, error: undefined })}
                        onCommit={commitEdit}
                        onCancel={() => {
                          setEditing(null);
                          focusGrid();
                        }}
                      />
                    ) : c === 0 ? (
                      <NameCell
                        row={row}
                        data={data}
                        guide={guides[r]!}
                        isWp={wpColumn ? current(data, wpColumn) === 'true' : !!data.row.wp}
                        readOnly={props.readOnly}
                        onDragStart={(e) => startDrag(e, r)}
                      />
                    ) : col.editor === 'check' ? (
                      <span className={`sg__check${current(data, col) === 'true' ? ' is-on' : ''}`}>
                        {current(data, col) === 'true' ? <Icon name="check" /> : editable ? <span className="sg__check-box" /> : blocked && data.row.inheritedWp ? <span className="sg__check-inherited">↑</span> : null}
                      </span>
                    ) : col.key === 'Gaps' && data.row.gap ? (
                      <span className="sg__gap">⚠</span>
                    ) : col.key === 'CamEstimate' && data.row.camEntered ? (
                      <span className="sg__cam-entered">
                        <Icon name="history" /> <strong>[{data.row.camEntered}]</strong> {display(data.row, col)}
                      </span>
                    ) : col.key === 'Cam' ? (
                      camCell(data)
                    ) : col.editor && col.editor in lookups ? (
                      lookups[col.editor as 'cam' | 'category' | 'mpk'].find((o) => o.value === (state?.value ?? rawValue(data.row, col)))?.label ?? state?.value ?? display(data.row, col)
                    ) : (
                      state?.value ?? display(data.row, col)
                    )}
                  </div>
                );
              })}
            </div>
          );
        })}
        {drag && (
          <div
            className={`sg__root-drop${drag.target?.kind === 'root-end' ? ' is-target' : ''}`}
            style={{ top: HEADER_HEIGHT + virtualizer.getTotalSize() + 4, left: 0, width: Math.min(totalWidth, (scroller.current?.clientWidth ?? frozen) - 4) }}
          >
            ⤒ Upuść tutaj – na najwyższy poziom struktury (na koniec)
          </div>
        )}
        {drag?.target && drag.target.kind !== 'inside' && drag.target.kind !== 'root-end' && (
          <div
            className="sg__drop-line"
            style={{
              top: HEADER_HEIGHT + (drag.target.index + (drag.target.kind === 'after' ? 1 : 0)) * ROW_HEIGHT - 1,
              left: 28 + (visibleRows[drag.target.index]?.depth ?? 0) * 18,
              width: frozen - 28 - (visibleRows[drag.target.index]?.depth ?? 0) * 18,
            }}
          />
        )}
      </div>
      {visibleRows.length === 0 && <div className="sg__empty muted">{search ? 'Żaden wiersz nie pasuje do wyszukiwania.' : 'Struktura jest pusta.'}</div>}
      {camEdit && camColumn && (
        <CamDialog
          wp={camEdit.row.name}
          values={Object.fromEntries([camColumn, ...props.camColumns].map((c) => [c.key, current(camEdit, c)]))}
          options={lookups.cam}
          onClose={() => {
            setCamEdit(null);
            focusGrid();
          }}
          onSave={(values) => saveCams(camEdit, values)}
        />
      )}
    </div>
  );
}

/** Położenie (px od lewej kolumny nazwy) linii drzewa poziomu k – środek przycisku rozwijania węzła głębokości k (uchwyt 14 + odstęp 4 + pół przycisku 10). */
const guideX = (k: number) => k * 18 + 28;

function NameCell({ row, data, guide, isWp, readOnly, onDragStart }: {
  row: Row<GridRow>; data: GridRow; guide: { last: boolean; through: boolean[] }; isWp: boolean; readOnly: boolean; onDragStart: (e: ReactPointerEvent) => void;
}) {
  const canExpand = row.getCanExpand();
  const d = row.depth;
  const sums = row.subRows.some((s) => s.original.row.kind === 'objective');
  const role = nodeRole(data.row, isWp, sums, !!data.candidate);
  return (
    <span className={`sg__name is-${role.tone}`} style={{ paddingLeft: d * 18 }}>
      {guide.through.map((on, k) => on && <span key={k} className="sg__guide" style={{ left: guideX(k) }} />)}
      {d > 0 && (
        <>
          <span className={`sg__guide${guide.last ? ' is-end' : ''}`} style={{ left: guideX(d - 1) }} />
          <span className="sg__guide-elbow" style={{ left: guideX(d - 1), width: canExpand ? 8 : 26 }} />
        </>
      )}
      {canExpand && row.getIsExpanded() && <span className="sg__guide is-start" style={{ left: guideX(d) }} />}
      {data.node && !readOnly ? (
        <span className="sg__grip" onPointerDown={onDragStart} title="Przeciągnij, aby przenieść węzeł (z zaznaczonymi)" aria-hidden="true">
          ⋮⋮
        </span>
      ) : (
        <span className="sg__grip is-empty" />
      )}
      <button
        type="button"
        className="sg__toggle"
        style={{ visibility: canExpand ? 'visible' : 'hidden' }}
        tabIndex={-1}
        aria-label={row.getIsExpanded() ? 'Zwiń wiersz' : 'Rozwiń wiersz'}
        onPointerDown={(e) => e.stopPropagation()}
        onClick={(e) => {
          e.stopPropagation();
          row.toggleExpanded();
        }}
      >
        <Icon name={row.getIsExpanded() ? 'down' : 'next'} />
      </button>
      <span className={`sg__kind is-${role.tone}`} title={role.title}>
        <Icon name={role.icon} />
      </span>
      <span className="sg__label">{data.row.name}</span>
      {isWp && <span className="sg__badge is-wp">WP</span>}
      {data.candidate && <span className="sg__badge">nowy</span>}
      {data.pending && <span className="sg__flag is-new" title="Nowy węzeł – sumy po zapisie struktury" />}
      {data.moved && <span className="sg__flag is-moved" title="Zmieniony w strukturze – niezapisany" />}
    </span>
  );
}

function CellEditor({ column, value, error, options, onChange, onCommit, onCancel }: {
  column: StructureColumn; value: string; error?: string; options: LookupOption[];
  onChange: (v: string) => void; onCommit: (move: 'down' | 'right' | 'none', picked?: string) => void; onCancel: () => void;
}) {
  const ref = useRef<HTMLInputElement>(null);
  const list = column.editor === 'cam' || column.editor === 'category' || column.editor === 'mpk';
  // Edycja rozpoczęta wpisaniem znaku – znak staje się frazą wyszukiwania listy.
  const [query, setQuery] = useState(() => (list && !options.some((o) => o.value === value) ? value : ''));
  useEffect(() => {
    ref.current?.focus();
    if (!list) ref.current?.setSelectionRange(value.length, value.length);
  }, []); // eslint-disable-line react-hooks/exhaustive-deps
  const filtered = list ? options.filter((o) => normalizeText(`${o.value} ${o.label}`).includes(normalizeText(query))).slice(0, 80) : [];
  const [hi, setHi] = useState(() => (query.trim() ? 1 : 0));
  // Lista wyboru nad tabelą (komórka obcina zawartość) – pod polem edycji.
  const [at, setAt] = useState<{ left: number; top: number } | null>(null);
  useLayoutEffect(() => {
    if (!list || !ref.current) return;
    const rect = ref.current.getBoundingClientRect();
    const below = window.innerHeight - rect.bottom > 270;
    setAt({ left: Math.min(rect.left, window.innerWidth - 290), top: below ? rect.bottom + 2 : Math.max(8, rect.top - 264) });
  }, [list]);
  const pick = (v: string) => {
    onCommit('down', v);
  };
  return (
    <div className={`sg__editor${error ? ' has-error' : ''}`} onPointerDown={(e) => e.stopPropagation()}>
      <input
        ref={ref}
        className="sg__input"
        value={list ? query : value}
        placeholder={list ? (options.find((o) => o.value === value)?.label ?? 'Szukaj…') : column.editor === 'date' ? 'RRRR-MM-DD' : undefined}
        title={error}
        onChange={(e) => (list ? (setQuery(e.target.value), setHi(e.target.value.trim() ? 1 : 0)) : onChange(e.target.value))}
        onBlur={() => !list && onCommit('none')}
        onKeyDown={(e) => {
          e.stopPropagation();
          if (e.key === 'Escape') onCancel();
          else if (list && e.key === 'ArrowDown') (e.preventDefault(), setHi((h) => Math.min(filtered.length, h + 1)));
          else if (list && e.key === 'ArrowUp') (e.preventDefault(), setHi((h) => Math.max(0, h - 1)));
          else if (e.key === 'Enter') {
            e.preventDefault();
            if (list) { if (hi === 0) pick(''); else if (filtered[hi - 1]) pick(filtered[hi - 1]!.value); }
            else onCommit('down');
          } else if (e.key === 'Tab') {
            e.preventDefault();
            if (!list) onCommit('right');
          }
        }}
      />
      {error && <div className="sg__error">{error}</div>}
      {list && at && createPortal(
        <ul className="sg__options" role="listbox" style={{ left: at.left, top: at.top }}>
          <li role="option" aria-selected={hi === 0} className={hi === 0 ? 'is-hi' : undefined} onPointerDown={(e) => (e.preventDefault(), pick(''))}>
            <em>— brak —</em>
          </li>
          {filtered.map((o, i) => (
            <li key={o.value} role="option" aria-selected={hi === i + 1} className={hi === i + 1 ? 'is-hi' : undefined} onPointerDown={(e) => (e.preventDefault(), pick(o.value))}>
              {o.label} {o.label !== o.value && <span className="muted mono">{o.value}</span>}
            </li>
          ))}
          {filtered.length === 0 && <li className="muted">Brak pozycji</li>}
        </ul>,
        document.body,
      )}
    </div>
  );
}

export { cellKey };
