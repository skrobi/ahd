import { describe, expect, it } from 'vitest';
import type { StructureColumn, StructureGridRow, StructureRow } from '../../../bridge/contracts/structure';
import { moveNodes, virtualNode, addNode } from '../objectives/tree';
import { composeRows, display, parseCheck, parseDate, parseNumber, parseTsv, rawValue, toTsv, type GridRow } from './model';

const row = (id: string, parentId: string | null, kind: 'objective' | 'p1s', name: string, extra: Partial<StructureRow> = {}): StructureGridRow => ({
  row: {
    id, parentId, depth: 0, kind, nodeKey: kind === 'objective' ? Number(id.slice(3)) : null, isVirtual: false, name, wbsElement: null, p1s: null, note: null, isGreyed: false,
    wp: null, cam: null, costCategory: null, wps: [], gap: null, hasChildren: false, status: null, camEstimate: null, camTone: null, ...extra,
  },
  editable: ['Name'],
});
const n = (key: number, parentKey: number | null, sortOrder: number, name: string) => ({ ...virtualNode(key, parentKey, name), sortOrder });
const saved = [n(1, null, 0, 'A'), n(2, 1, 0, 'B'), n(3, null, 1, 'C')];
const server = [
  row('po:1', null, 'objective', 'A'), row('po:2', 'po:1', 'objective', 'B'), row('p1s:x', 'po:2', 'p1s', 'X'), row('p1s:y', 'p1s:x', 'p1s', 'Y'),
  row('po:3', null, 'objective', 'C'), row('p1s:#poza', null, 'p1s', 'Spoza'),
];
const shape = (rows: GridRow[], d = 0): string =>
  rows.map((r) => [`${'.'.repeat(d)}${r.row.name}${r.pending ? '*' : ''}${r.moved ? '~' : ''}`, shape(r.subRows, d + 1)].filter(Boolean).join(' ')).join(' ');

describe('tabela struktury – wiersze', () => {
  it('nakładka z rozwinięciem P1S i wiersze spoza nakładki', () => {
    expect(shape(composeRows(server, null, saved))).toBe('A .B ..X ...Y C Spoza');
  });

  it('drzewo robocze: przeniesienie z P1S pod spodem, nowy węzeł bez sum', () => {
    let draft = moveNodes(saved, [2], 3, 0);
    draft = addNode(draft, virtualNode(-5, null, 'Nowy'), 0);
    expect(shape(composeRows(server, draft, saved))).toBe('Nowy* A C .B~ ..X ...Y Spoza');
  });
});

describe('tabela struktury – komórki', () => {
  const col = (key: string): StructureColumn => ({ key, header: key, group: 'g', description: '', width: 100, mono: false, right: true, editor: null });
  const r = row('po:1', null, 'objective', 'A', { bacHours: 1234.5, spi: 0.987, percentSpent: 45.25, wp: 'AC.1', parts: 12, partsDelivered: 5 }).row;

  it('formatuje liczby, wskaźniki, procenty, WP, części', () => {
    expect(display(r, col('BacHours'))).toBe('1234,50');   // pl-PL: grupy od 5 cyfr
    expect(display(r, col('Spi'))).toBe('0,99');
    expect(display(r, col('PercentSpent'))).toBe('45,3%');
    expect(display(r, col('Wp'))).toBe('WP');
    expect(display(r, col('Parts'))).toBe('12 / 5');
    expect(rawValue(r, col('BacHours'))).toBe('1234,5');
  });

  it('odczytuje liczby, daty i znacznik WP jak z Excela', () => {
    expect(parseNumber('1 234,50')).toBe('1234,5');
    expect(parseNumber('1,234.5')).toBe('1234.5'.replace('.', ','));
    expect(parseNumber('12 000 zł')).toBe('12000');
    expect(parseNumber('abc')).toBeNull();
    expect(parseDate('2026-3-1')).toBe('2026-03-01');
    expect(parseDate('01.03.2026')).toBe('2026-03-01');
    expect(parseDate('2026-02-30')).toBeNull();
    expect(parseCheck('WP')).toBe('true');
    expect(parseCheck('')).toBe('false');
  });

  it('schowek TSV w obie strony (z cudzysłowami)', () => {
    expect(parseTsv('a\tb\r\nc\t"d\te"\r\n')).toEqual([['a', 'b'], ['c', 'd\te']]);
    expect(toTsv([['a', 'b\tc']])).toBe('a\t"b\tc"');
  });
});
