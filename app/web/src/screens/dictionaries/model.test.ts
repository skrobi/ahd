import { describe, expect, it } from 'vitest';
import type { DictionaryColumn, DictionaryTable } from '../../bridge/contracts/dictionaries';
import {
  addRow, displayCell, fromTable, getDraft, hasChanges, issueRows, isModified, isNew, pending, putDraft, removeRows, saveRows, setCells, undo,
  unsavedDictionaries, visibleRows,
} from './model';

const col = (name: string, extra: Partial<DictionaryColumn> = {}): DictionaryColumn => ({
  name, type: 'text', key: false, required: false, choices: null, lookup: null, note: '', ...extra,
});

const table = (): DictionaryTable => ({
  code: 'cost-category',
  project: 'M28',
  name: 'Cost Category',
  description: '',
  columns: [col('Kod', { key: true, required: true }), col('Stawka', { type: 'decimal' }), col('CAM', { lookup: 'persons' })],
  rows: [
    { rowId: 1, version: 3, cells: ['A', '12,5', 'e123'], inherited: false, problems: [] },
    { rowId: 2, version: 1, cells: ['Ł-B', '2', null], inherited: false, problems: [{ column: 2, level: 'warning', message: 'brak CAM' }] },
    { rowId: 9, version: 4, cells: ['GLOB', '100', null], inherited: true, problems: [] },
  ],
  lookups: { persons: [{ value: 'e123', label: 'Anna Nowak' }] },
  readAt: '2026-12-03T10:00:00Z',
});

describe('edytor słownika – model', () => {
  it('wiersze z tabeli bez zmian', () => {
    const d = fromTable(table());
    expect(d.rows).toHaveLength(3);
    expect(hasChanges(d)).toBe(false);
    expect(saveRows(d).rows.map((r) => r.rowId)).toEqual([1, 2]); // dziedziczony bez zmian – nie wysyłany
  });

  it('zmiana komórki, problem komórki i cofanie', () => {
    const d0 = fromTable(table());
    const d1 = setCells(d0, [{ key: 'r1', column: 2, value: 'e123', problem: null }]);
    expect(isModified(d1.rows[1]!)).toBe(true);
    expect(d1.rows[1]!.problems).toEqual([]);
    expect(pending(d1)).toEqual({ added: 0, changed: 1, removed: 0 });
    const d2 = undo(d1);
    expect(d2.rows[1]!.cells[2]).toBeNull();
    expect(d2.rows[1]!.problems).toHaveLength(1);
    expect(hasChanges(d2)).toBe(false);
  });

  it('ta sama wartość – bez zmiany i bez wpisu cofania', () => {
    const d0 = fromTable(table());
    expect(setCells(d0, [{ key: 'r0', column: 0, value: 'A', problem: null }])).toBe(d0);
  });

  it('powrót do wartości z bazy – wiersz bez zmian', () => {
    const d1 = setCells(fromTable(table()), [{ key: 'r0', column: 1, value: '13', problem: null }]);
    const d2 = setCells(d1, [{ key: 'r0', column: 1, value: '12,5', problem: null }]);
    expect(hasChanges(d2)).toBe(false);
  });

  it('nowy wiersz za wskazanym, usuwanie – dziedziczone zostają, z bazy do usunięcia', () => {
    const { draft: d1, key } = addRow(fromTable(table()), 3, 'r0');
    expect(d1.rows.map((r) => r.key)).toEqual(['r0', key, 'r1', 'r2']);
    expect(isNew(d1.rows[1]!)).toBe(true);
    const r = removeRows(d1, [key, 'r1', 'r2']);
    expect(r.removed).toBe(2);
    expect(r.inherited).toBe(1);
    expect(r.draft.rows.map((x) => x.key)).toEqual(['r0', 'r2']);
    expect(r.draft.removed).toEqual([{ rowId: 2, version: 1, cells: ['Ł-B', '2', null] }]); // nowy wiersz nie trafia do usuniętych
    expect(pending(r.draft)).toEqual({ added: 0, changed: 0, removed: 1 });
  });

  it('zmieniony wiersz dziedziczony – zapis jako zmiana programu (bez RowId); indeks problemu zapisu → wiersz', () => {
    const d = setCells(fromTable(table()), [{ key: 'r2', column: 1, value: '120', problem: null }]);
    const s = saveRows(d);
    expect(s.rows[2]).toEqual({ rowId: null, version: null, cells: ['GLOB', '120', null] });
    expect(s.keys).toEqual(['r0', 'r1', 'r2']);
    const map = issueRows([{ level: 'error', message: 'duplikat', element: 'wiersz 3', row: 2 }, { level: 'warning', message: 'ogólny', element: null, row: null }], s.keys);
    expect([...map.keys()]).toEqual(['r2']);
  });

  it('filtr po wartości i opisie (bez polskich znaków), sortowanie liczbowe', () => {
    const t = table();
    const d = fromTable(t);
    expect(visibleRows(d, t.columns, t.lookups, 'nowak', null).map((r) => r.key)).toEqual(['r0']);
    expect(visibleRows(d, t.columns, t.lookups, 'l-b', null).map((r) => r.key)).toEqual(['r1']);
    expect(visibleRows(d, t.columns, t.lookups, '', { column: 1, desc: false }).map((r) => r.key)).toEqual(['r1', 'r0', 'r2']);
    expect(visibleRows(d, t.columns, t.lookups, '', null, true).map((r) => r.key)).toEqual(['r1']);
    expect(displayCell(t.columns[2]!, 'E123', t.lookups)).toBe('Anna Nowak');
  });

  it('wersje robocze tylko ze zmianami, w zakresie programu', () => {
    const d = setCells(fromTable(table()), [{ key: 'r0', column: 1, value: '1', problem: null }]);
    putDraft(d);
    expect(getDraft('M28', 'cost-category')).toBe(d);
    expect(unsavedDictionaries('M28')).toEqual(['cost-category']);
    expect(unsavedDictionaries(null)).toEqual([]);
    putDraft(undo(d));
    expect(getDraft('M28', 'cost-category')).toBeUndefined();
  });
});
