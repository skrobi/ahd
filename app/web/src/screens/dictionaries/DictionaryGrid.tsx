import { useVirtualizer } from '@tanstack/react-virtual';
import { createPortal } from 'react-dom';
import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ClipboardEvent, type PointerEvent as ReactPointerEvent, type KeyboardEvent as ReactKeyboardEvent } from 'react';
import { dependentKey, type DictionaryColumn, type DictionaryIssue } from '../../bridge/contracts/dictionaries';
import type { LookupOption } from '../../bridge/contracts/structure';
import { Icon } from '../../ui/icons';
import { useUserSetting } from '../../settings/userSettings';
import { normalizeText } from '../../ui/table';
import { parseTsv, toTsv } from '../projects/structure/model';
import { displayCell, isModified, isNew, type DraftRow, type Sort } from './model';

const ROW_HEIGHT = 30;
const HEADER_HEIGHT = 32;
const NUMBER_WIDTH = 64;

/**
 * Wpis do komórki z tabeli (tekst jak wpisany / wklejony) – sprawdza C# (Dictionaries.CheckCells). key – wiersz tabeli; null –
 * wiersz do dopisania na końcu (wklejenie za ostatni wiersz), append – jego numer (0, 1, …).
 */
export type CellInput = { key: string | null; append?: number; column: number; text: string | null };

type Props = {
  /** Nazwa słownika – klucz zapamiętanych szerokości kolumn (ustawienie „dictionaries.widths”). */
  dictionary: string;
  columns: DictionaryColumn[];
  lookups: Record<string, LookupOption[]>;
  rows: DraftRow[];
  sort: Sort;
  onSort: (sort: Sort) => void;
  /** Problemy ostatniego zapisu przypisane do wierszy (klucz wiersza). */
  rowIssues: Map<string, DictionaryIssue[]>;
  onInput: (cells: CellInput[]) => void;
  onAddRow: (after: string | undefined) => void;
  onRemoveRows: (keys: string[]) => void;
  onUndo: () => void;
  onHistory: (row: DraftRow) => void;
  onNotice: (text: string) => void;
  /** Wiersze zaznaczenia (klucze) – „Usuń wiersze”, „Historia” na pasku. */
  onSelection: (keys: string[]) => void;
  /** Przejście do wiersza (nowy wiersz, wiersz z problemem zapisu); seq – kolejne żądanie. */
  focus: { key: string; seq: number } | null;
  disabled: boolean;
};

type Cell = { r: number; c: number };

const MIN_WIDTH = 48;
const MAX_WIDTH = 900;

const widthOf = (column: DictionaryColumn) =>
  column.lookup ? 220 : column.type === 'boolean' ? 90 : column.type === 'date' ? 120 : Math.max(110, Math.min(280, column.name.length * 8 + 48));

/**
 * Lista wyboru komórki: pozycje słownika powiązanego (lista zależna – tylko pozycje dla wartości kolumny lookupBy wiersza; bez nich – wpis
 * tekstowy), wartości dozwolone, tak / nie; null – wpis tekstowy.
 */
export function optionsOf(column: DictionaryColumn, lookups: Record<string, LookupOption[]>, parent?: string | null): LookupOption[] | null {
  if (column.lookup && column.lookupBy) return lookups[dependentKey(column.lookup, parent ?? '')] ?? null;
  if (column.lookup) return lookups[column.lookup] ?? [];
  if (column.type === 'choice' && column.choices) return column.choices.map((v) => ({ value: v, label: v }));
  if (column.type === 'boolean') return [{ value: 'tak', label: 'tak' }, { value: 'nie', label: 'nie' }];
  return null;
}

/**
 * Tabela słownika jak arkusz (dotychczasowa DictionaryGrid WPF): strzałki, Shift – zakres, Enter / F2 / pisanie – edycja (lista wyboru
 * w kolumnach powiązanych i z wartościami dozwolonymi), Tab, Esc, Delete – wyczyść, Ctrl+C / Ctrl+V (TSV z Excela), Ctrl+D – wypełnij
 * w dół, Ctrl+Z – cofnij, Insert – nowy wiersz, Ctrl+minus – usuń wiersze. Klik w nagłówek – sortowanie; w numer wiersza – cały wiersz.
 */
export function DictionaryGrid(props: Props) {
  const { columns, lookups, rows, rowIssues, disabled } = props;
  const scroller = useRef<HTMLDivElement>(null);
  const [active, setActive] = useState<Cell>({ r: 0, c: 0 });
  const [anchor, setAnchor] = useState<Cell>({ r: 0, c: 0 });
  const [editing, setEditing] = useState<{ cell: Cell; value: string } | null>(null);
  // Szerokości kolumn: przeciągnięcie prawej krawędzi nagłówka (dwuklik – domyślna); zapamiętane dla użytkownika per słownik.
  const [saved, setSaved] = useUserSetting<Record<string, Record<string, number>>>('dictionaries.widths', {});
  const own = saved[props.dictionary];
  const [dragged, setDragged] = useState<{ c: number; width: number } | null>(null);
  const widths = useMemo(
    () => columns.map((column, c) => (dragged?.c === c ? dragged.width : own?.[column.name] ?? widthOf(column))),
    [columns, own, dragged],
  );
  const storeWidth = (name: string, width: number | null) => {
    const next = { ...(own ?? {}) };
    if (width === null) delete next[name];
    else next[name] = width;
    setSaved({ ...saved, [props.dictionary]: next });
  };
  const startResize = (e: ReactPointerEvent<HTMLSpanElement>, c: number) => {
    e.preventDefault();
    e.stopPropagation();
    const name = columns[c]!.name;
    const startX = e.clientX;
    const start = widths[c]!;
    let current = start;
    const move = (ev: PointerEvent) => {
      current = Math.max(MIN_WIDTH, Math.min(MAX_WIDTH, Math.round(start + ev.clientX - startX)));
      setDragged({ c, width: current });
    };
    const up = () => {
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerup', up);
      setDragged(null);
      if (current !== start) storeWidth(name, current);
    };
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', up);
  };
  // Lewa krawędź kolumny (za kolumną numeru wiersza) – przewijanie do aktywnej komórki.
  const lefts = useMemo(() => widths.map((_, i) => NUMBER_WIDTH + widths.slice(0, i).reduce((s, w) => s + w, 0)), [widths]);
  const totalWidth = NUMBER_WIDTH + widths.reduce((s, w) => s + w, 0);
  const virtualizer = useVirtualizer({ count: rows.length, getScrollElement: () => scroller.current, estimateSize: () => ROW_HEIGHT, overscan: 12 });

  const range = useMemo(
    () => ({ r1: Math.min(active.r, anchor.r), r2: Math.max(active.r, anchor.r), c1: Math.min(active.c, anchor.c), c2: Math.max(active.c, anchor.c) }),
    [active, anchor],
  );
  const clamp = (cell: Cell): Cell => ({ r: Math.max(0, Math.min(rows.length - 1, cell.r)), c: Math.max(0, Math.min(columns.length - 1, cell.c)) });
  const focusGrid = () => scroller.current?.focus({ preventScroll: true });
  const goTo = (cell: Cell, extend = false) => {
    const next = clamp(cell);
    setActive(next);
    if (!extend) setAnchor(next);
    if (next.r >= 0) virtualizer.scrollToIndex(next.r, { align: 'auto' });
    const el = scroller.current;
    if (el) {
      const left = lefts[next.c] ?? 0;
      const width = widths[next.c] ?? 0;
      if (left - NUMBER_WIDTH < el.scrollLeft) el.scrollLeft = left - NUMBER_WIDTH;
      else if (left + width > el.scrollLeft + el.clientWidth) el.scrollLeft = left + width - el.clientWidth;
    }
  };

  // Wiersze się zmieniły (filtr, usunięcie) – aktywna komórka w granicach tabeli.
  useEffect(() => {
    if (rows.length && (active.r >= rows.length || anchor.r >= rows.length)) {
      const next = clamp(active);
      setActive(next);
      setAnchor(next);
    }
  }, [rows.length]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (!props.focus) return;
    const r = rows.findIndex((x) => x.key === props.focus!.key);
    if (r >= 0) {
      goTo({ r, c: 0 });
      focusGrid();
    }
  }, [props.focus?.seq]); // eslint-disable-line react-hooks/exhaustive-deps

  const selectedKeys = () => rows.slice(range.r1, range.r2 + 1).map((r) => r.key);
  const selectionSignature = rows.slice(range.r1, range.r2 + 1).map((r) => r.key).join('|');
  useEffect(() => props.onSelection(selectionSignature ? selectionSignature.split('|') : []), [selectionSignature]); // eslint-disable-line react-hooks/exhaustive-deps
  const input = (cells: Array<{ r: number; c: number; text: string | null }>) => {
    if (disabled) return;
    const list = cells
      .filter((x) => x.r >= 0 && x.c >= 0 && x.c < columns.length)
      .map<CellInput>((x) => (x.r < rows.length ? { key: rows[x.r]!.key, column: x.c, text: x.text } : { key: null, append: x.r - rows.length, column: x.c, text: x.text }));
    if (list.length) props.onInput(list);
  };

  const startEdit = (cell: Cell, initial?: string) => {
    if (disabled || !rows[cell.r]) return;
    const column = columns[cell.c]!;
    if (column.type === 'boolean' && initial === undefined) {
      const current = rows[cell.r]!.cells[cell.c];
      input([{ ...cell, text: current === 'tak' ? 'nie' : 'tak' }]);
      return;
    }
    setEditing({ cell, value: initial ?? rows[cell.r]!.cells[cell.c] ?? '' });
  };

  const commitEdit = (move: 'down' | 'right' | 'none', picked?: string) => {
    if (!editing) return;
    const text = picked ?? editing.value;
    const at = editing.cell;
    if ((rows[at.r]?.cells[at.c] ?? '') !== text) input([{ ...at, text: text === '' ? null : text }]);
    setEditing(null);
    focusGrid();
    if (move === 'down') goTo({ r: at.r + 1, c: at.c });
    if (move === 'right') goTo({ r: at.r, c: at.c + 1 });
  };

  const onKeyDown = (e: ReactKeyboardEvent) => {
    if (editing) return;
    const ctrl = e.ctrlKey || e.metaKey;
    const key = e.key;
    const handled = () => e.preventDefault();
    const page = Math.max(1, Math.floor((scroller.current?.clientHeight ?? 300) / ROW_HEIGHT) - 2);
    const moves: Record<string, Cell> = {
      ArrowDown: { r: active.r + 1, c: active.c },
      ArrowUp: { r: active.r - 1, c: active.c },
      ArrowRight: { r: active.r, c: active.c + 1 },
      ArrowLeft: { r: active.r, c: active.c - 1 },
      PageDown: { r: active.r + page, c: active.c },
      PageUp: { r: active.r - page, c: active.c },
      Home: { r: ctrl ? 0 : active.r, c: 0 },
      End: { r: ctrl ? rows.length - 1 : active.r, c: columns.length - 1 },
    };
    if (moves[key]) {
      handled();
      goTo(moves[key]!, e.shiftKey);
    } else if (key === 'Tab') {
      handled();
      goTo({ r: active.r, c: active.c + (e.shiftKey ? -1 : 1) });
    } else if (key === 'Escape') {
      setAnchor(active);
    } else if (key === 'Enter' || key === 'F2') {
      handled();
      if (ctrl) props.onAddRow(rows[active.r]?.key);
      else startEdit(active);
    } else if (key === 'Insert') {
      handled();
      props.onAddRow(rows[active.r]?.key);
    } else if (ctrl && (key === '-' || key === 'Subtract')) {
      handled();
      props.onRemoveRows(selectedKeys());
    } else if (key === ' ' && columns[active.c]?.type === 'boolean') {
      handled();
      startEdit(active);
    } else if (key === 'Delete' || key === 'Backspace') {
      handled();
      const cells = [];
      for (let r = range.r1; r <= range.r2; r++) for (let c = range.c1; c <= range.c2; c++) if (rows[r]?.cells[c] != null) cells.push({ r, c, text: null });
      input(cells);
    } else if (ctrl && key.toLowerCase() === 'd') {
      handled();
      const cells = [];
      for (let c = range.c1; c <= range.c2; c++) {
        const value = rows[range.r1]?.cells[c] ?? null;
        for (let r = range.r1 + 1; r <= range.r2; r++) cells.push({ r, c, text: value });
      }
      input(cells);
    } else if (ctrl && key.toLowerCase() === 'z') {
      handled();
      props.onUndo();
    } else if (ctrl && key.toLowerCase() === 'a') {
      handled();
      setAnchor({ r: 0, c: 0 });
      setActive({ r: rows.length - 1, c: columns.length - 1 });
    } else if (ctrl && key.toLowerCase() === 'h') {
      handled();
      const row = rows[active.r];
      if (row) props.onHistory(row);
    } else if (!ctrl && !e.altKey && key.length === 1 && rows.length > 0) {
      handled();
      startEdit(active, key);
    }
  };

  const onCopy = (e: ClipboardEvent) => {
    if (editing) return;
    const cells: string[][] = [];
    for (let r = range.r1; r <= range.r2; r++) {
      const row = rows[r];
      if (!row) continue;
      const line: string[] = [];
      for (let c = range.c1; c <= range.c2; c++) line.push(row.cells[c] ?? '');
      cells.push(line);
    }
    e.clipboardData.setData('text/plain', toTsv(cells));
    e.preventDefault();
    props.onNotice(`Skopiowano ${cells.length} × ${range.c2 - range.c1 + 1} komórek.`);
  };

  const onPaste = (e: ClipboardEvent) => {
    if (editing) return;
    e.preventDefault();
    if (disabled) return;
    const block = parseTsv(e.clipboardData.getData('text/plain'));
    if (block.length === 0) return;
    const cells: Array<{ r: number; c: number; text: string | null }> = [];
    if (block.length === 1 && block[0]!.length === 1 && (range.r2 > range.r1 || range.c2 > range.c1)) {
      for (let r = range.r1; r <= range.r2; r++) for (let c = range.c1; c <= range.c2; c++) cells.push({ r, c, text: block[0]![0]! || null });
    } else block.forEach((line, dr) => line.forEach((text, dc) => cells.push({ r: range.r1 + dr, c: range.c1 + dc, text: text || null })));
    // Wklejenie za ostatni wiersz – brakujące wiersze dopisywane (jak w WPF); kolumny poza tabelą pomijane.
    const outside = cells.filter((x) => x.c >= columns.length).length;
    input(cells);
    if (outside) props.onNotice(`Pominięto ${outside} komórek poza ostatnią kolumną.`);
  };

  const sortBy = (c: number) => {
    const s = props.sort;
    props.onSort(!s || s.column !== c ? { column: c, desc: false } : !s.desc ? { column: c, desc: true } : null);
  };

  return (
    <div
      ref={scroller}
      className={`dg${disabled ? ' is-disabled' : ''}`}
      tabIndex={0}
      role="grid"
      aria-rowcount={rows.length}
      aria-colcount={columns.length}
      onKeyDown={onKeyDown}
      onCopy={onCopy}
      onPaste={onPaste}
    >
      <div className="dg__inner" style={{ width: totalWidth, height: HEADER_HEIGHT + virtualizer.getTotalSize() }}>
        <div className="dg__head" style={{ width: totalWidth }} role="row">
          <div className="dg__th dg__num" style={{ width: NUMBER_WIDTH }} title="Numer wiersza – klik: zaznacz wiersz">
            #
          </div>
          {columns.map((column, c) => (
            <div
              key={column.name}
              role="columnheader"
              className={`dg__th${column.type === 'decimal' || column.type === 'integer' ? ' is-right' : ''}`}
              style={{ width: widths[c] }}
              title={column.note || column.name}
              aria-sort={props.sort?.column === c ? (props.sort.desc ? 'descending' : 'ascending') : undefined}
            >
              <button type="button" onClick={() => sortBy(c)}>
                {column.key && <span className="dg__key" title="Kolumna klucza">⚿</span>}
                <span className="dg__th-name">{column.name}</span>
                {column.required && <span className="dg__req" title="Wartość wymagana">*</span>}
                {props.sort?.column === c && <Icon name={props.sort.desc ? 'down' : 'up'} />}
              </button>
              <span
                className="dg__resize"
                title="Przeciągnij – szerokość kolumny; dwuklik – domyślna"
                onPointerDown={(e) => startResize(e, c)}
                onClick={(e) => e.stopPropagation()}
                onDoubleClick={(e) => {
                  e.stopPropagation();
                  storeWidth(column.name, null);
                }}
              />
            </div>
          ))}
        </div>
        {virtualizer.getVirtualItems().map((item) => {
          const r = item.index;
          const row = rows[r]!;
          const issues = rowIssues.get(row.key);
          const issueTone = issues?.some((i) => i.level === 'error') ? 'crit' : issues ? 'warn' : null;
          const state = isNew(row) ? 'is-new' : isModified(row) ? 'is-modified' : '';
          return (
            <div
              key={row.key}
              role="row"
              className={`dg__row ${state}${row.inherited ? ' is-inherited' : ''}${issueTone ? ` tone-${issueTone}` : ''}`}
              style={{ transform: `translateY(${HEADER_HEIGHT + item.start}px)`, width: totalWidth }}
            >
              <div
                className="dg__td dg__num"
                style={{ width: NUMBER_WIDTH }}
                title={[
                  issues?.map((i) => i.message).join('\n'),
                  row.inherited && 'Pozycja słownika globalnego – zmiana zapisze się jako zmiana programu; usunąć jej tu nie można.',
                  isNew(row) ? 'Nowy wiersz (niezapisany)' : isModified(row) ? 'Zmieniony (niezapisany)' : null,
                ].filter(Boolean).join('\n') || undefined}
                onPointerDown={(e) => {
                  e.preventDefault();
                  setEditing(null);
                  focusGrid();
                  if (e.shiftKey) setActive({ r, c: columns.length - 1 });
                  else {
                    setAnchor({ r, c: 0 });
                    setActive({ r, c: columns.length - 1 });
                  }
                }}
                onDoubleClick={() => props.onHistory(row)}
              >
                <span className="dg__flag" />
                {r + 1}
                {row.inherited && <span className="dg__inh">glob.</span>}
              </div>
              {columns.map((column, c) => {
                const value = row.cells[c] ?? null;
                const problem = row.problems.find((p) => p.column === c);
                const isActive = active.r === r && active.c === c;
                const selected = r >= range.r1 && r <= range.r2 && c >= range.c1 && c <= range.c2;
                const changed = row.original !== null && (row.original[c] ?? '') !== (value ?? '');
                return (
                  <div
                    key={column.name}
                    role="gridcell"
                    aria-selected={selected}
                    className={[
                      'dg__td',
                      column.type === 'decimal' || column.type === 'integer' ? 'is-right' : '',
                      selected ? 'is-selected' : '',
                      isActive ? 'is-active' : '',
                      changed ? 'is-changed' : '',
                      problem ? `is-${problem.level}` : '',
                    ].filter(Boolean).join(' ')}
                    style={{ width: widths[c] }}
                    title={problem?.message ?? (column.lookup && value ? value : undefined)}
                    onPointerDown={(e) => {
                      if (editing && editing.cell.r === r && editing.cell.c === c) return;
                      e.preventDefault();
                      if (editing) commitEdit('none');
                      focusGrid();
                      if (e.shiftKey) setActive({ r, c });
                      else {
                        setActive({ r, c });
                        setAnchor({ r, c });
                      }
                    }}
                    onDoubleClick={() => startEdit({ r, c })}
                  >
                    {editing && editing.cell.r === r && editing.cell.c === c ? (
                      <CellEditor
                        column={column}
                        value={editing.value}
                        options={optionsOf(column, lookups, column.lookupBy ? row.cells[columns.findIndex((x) => x.name === column.lookupBy)] : null)}
                        onChange={(v) => setEditing({ ...editing, value: v })}
                        onCommit={commitEdit}
                        onCancel={() => {
                          setEditing(null);
                          focusGrid();
                        }}
                      />
                    ) : (
                      <span className="dg__value">{displayCell(column, value, lookups)}</span>
                    )}
                  </div>
                );
              })}
            </div>
          );
        })}
      </div>
    </div>
  );
}

function CellEditor({ column, value, options, onChange, onCommit, onCancel }: {
  column: DictionaryColumn; value: string; options: LookupOption[] | null;
  onChange: (v: string) => void; onCommit: (move: 'down' | 'right' | 'none', picked?: string) => void; onCancel: () => void;
}) {
  const ref = useRef<HTMLInputElement>(null);
  const list = options !== null;
  // Edycja rozpoczęta wpisaniem znaku – znak staje się frazą wyszukiwania listy.
  const [query, setQuery] = useState(() => (list && !options.some((o) => o.value === value) ? value : ''));
  useEffect(() => {
    ref.current?.focus();
    if (!list) ref.current?.setSelectionRange(value.length, value.length);
  }, []); // eslint-disable-line react-hooks/exhaustive-deps
  const filtered = list ? options.filter((o) => normalizeText(`${o.value} ${o.label}`).includes(normalizeText(query))).slice(0, 100) : [];
  const [hi, setHi] = useState(() => (query.trim() ? 1 : 0));
  const [at, setAt] = useState<{ left: number; top: number } | null>(null);
  useLayoutEffect(() => {
    if (!list || !ref.current) return;
    const rect = ref.current.getBoundingClientRect();
    const below = window.innerHeight - rect.bottom > 270;
    setAt({ left: Math.min(rect.left, window.innerWidth - 310), top: below ? rect.bottom + 2 : Math.max(8, rect.top - 264) });
  }, [list]);
  // Lista: wpis spoza listy też można zatwierdzić (C# sprawdzi i pokaże problem komórki – jak w WPF).
  const commitList = (move: 'down' | 'right') => {
    if (hi === 0) onCommit(move, query.trim() ? query : '');
    else if (filtered[hi - 1]) onCommit(move, filtered[hi - 1]!.value);
  };
  return (
    <div className="dg__editor" onPointerDown={(e) => e.stopPropagation()}>
      <input
        ref={ref}
        className="dg__input"
        value={list ? query : value}
        placeholder={list ? (options.find((o) => o.value === value)?.label ?? 'Szukaj…') : column.type === 'date' ? 'RRRR-MM-DD' : undefined}
        onChange={(e) => (list ? (setQuery(e.target.value), setHi(e.target.value.trim() && filtered.length ? 1 : 0)) : onChange(e.target.value))}
        onBlur={() => !list && onCommit('none')}
        onKeyDown={(e) => {
          e.stopPropagation();
          if (e.key === 'Escape') onCancel();
          else if (list && e.key === 'ArrowDown') (e.preventDefault(), setHi((h) => Math.min(filtered.length, h + 1)));
          else if (list && e.key === 'ArrowUp') (e.preventDefault(), setHi((h) => Math.max(0, h - 1)));
          else if (e.key === 'Enter') {
            e.preventDefault();
            if (list) commitList('down');
            else onCommit('down');
          } else if (e.key === 'Tab') {
            e.preventDefault();
            if (list) commitList('right');
            else onCommit('right');
          }
        }}
      />
      {list && at && createPortal(
        <ul className="dg__options" role="listbox" style={{ left: at.left, top: at.top }}>
          <li role="option" aria-selected={hi === 0} className={hi === 0 ? 'is-hi' : undefined} onPointerDown={(e) => (e.preventDefault(), onCommit('down', query.trim() ? query : ''))}>
            <em>{query.trim() ? `„${query.trim()}” (wpis)` : '— brak —'}</em>
          </li>
          {filtered.map((o, i) => (
            <li key={o.value} role="option" aria-selected={hi === i + 1} className={hi === i + 1 ? 'is-hi' : undefined} onPointerDown={(e) => (e.preventDefault(), onCommit('down', o.value))}>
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
