import { describe, expect, it } from 'vitest';
import type { StructureColumn, StructureGridRow, StructureRow } from '../../../bridge/contracts/structure';
import { moveNodes, virtualNode, addNode } from '../objectives/tree';
import { camSummary, composeRows, nodeRole, treeGuides, wpBlocked, wpConflict, display, parseCheck, parseDate, parseNumber, parseTsv, pendingEdits, rawValue, stageCells, toTsv, type GridRow } from './model';

const row = (id: string, parentId: string | null, kind: 'objective' | 'p1s', name: string, extra: Partial<StructureRow> = {}): StructureGridRow => ({
  row: {
    id, parentId, depth: 0, kind, nodeKey: kind === 'objective' ? Number(id.slice(3)) : null, isVirtual: false, name, wbsElement: null, p1s: null, note: null, isGreyed: false,
    wp: null, cam: null, costCategory: null, wps: [], gap: null, hasChildren: false, status: null, camEstimate: null, camTone: null, wpKey: null, inheritedWp: null, sameCodeAs: null, ...extra,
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

describe('tabela struktury – tryb edycji i nowe elementy z ACTUALS', () => {
  const element = { ...n(4, 1, 1, 'E'), isVirtual: false, wbsElement: 'M-1' };
  const tree = [...saved, element];
  const rows = [...server, row('po:4', 'po:1', 'objective', 'E', { wbsElement: 'M-1' })];
  const candidate = { wbsElement: 'M-1.5', parentKey: 4, parentName: 'E', acwp: 1200, hours: 7 };

  it('kandydaci tylko w trybie edycji, pod węzłem rodzica', () => {
    expect(shape(composeRows(rows, null, tree, false, [candidate]))).not.toContain('M-1.5');
    const edit = composeRows(rows, null, tree, true, [candidate]);
    const e = edit[0]!.subRows.find((r) => r.row.name === 'E')!;
    expect(e.subRows.map((r) => r.id)).toEqual(['new:M-1.5']);
    expect(e.subRows[0]!.candidate).toEqual(candidate);
    expect(e.subRows[0]!.editable).toEqual([]);
    expect(e.subRows[0]!.row.name).toBe('M-1.5 – nowy z ACTUALS');
    const named = composeRows(rows, null, tree, true, [{ ...candidate, name: ' Próby statyczne ' }])[0]!.subRows.find((r) => r.row.name === 'E')!;
    expect(named.subRows[0]!.row.name).toBe('Próby statyczne – nowy z ACTUALS');
  });

  it('kandydat już dodany do drzewa roboczego – bez wiersza „nowy”', () => {
    const draft = [...tree, { ...n(-1, 4, 0, 'M-1.5'), isVirtual: false, wbsElement: 'm-1.5' }];
    const e = composeRows(rows, draft, tree, true, [candidate])[0]!.subRows.find((r) => r.row.name === 'E')!;
    expect(e.subRows.map((r) => `${r.row.name}${r.pending ? '*' : ''}`)).toEqual(['M-1.5*']);
  });

  it('element CES edytowalny tylko w trybie edycji i nie w węźle wirtualnym', () => {
    const find = (rs: GridRow[], id: string): GridRow | undefined => rs.flatMap((r) => [r, ...(find(r.subRows, id) ? [find(r.subRows, id)!] : [])]).find((r) => r.id === id);
    expect(find(composeRows(rows, null, tree, false), 'po:4')!.editable).not.toContain('WbsElement');
    expect(find(composeRows(rows, null, tree, true), 'po:4')!.editable).toContain('WbsElement');
    expect(find(composeRows(rows, null, tree, true), 'po:1')!.editable).not.toContain('WbsElement');
  });

  it('WP: blokada pod WP przodka, przy WP w poddrzewie, przy kodzie przodka i w niezapisanym węźle', () => {
    const r = (extra: Partial<StructureRow>) => row('po:9', null, 'objective', 'X', extra).row;
    expect(wpBlocked(r({ wpKey: 'V-9' }))).toBeUndefined();
    expect(wpBlocked(r({ wpKey: 'V-9', wp: 'V-9', wps: ['V-9'] }))).toBeUndefined();
    expect(wpBlocked(r({ wpKey: null }))).toMatch(/zapisz strukturę/);
    expect(wpBlocked(r({ wpKey: 'A.1', inheritedWp: 'V-2' }))).toMatch(/pod WP V-2/);
    expect(wpBlocked(r({ wpKey: 'V-9', wps: ['A.1', 'A.2'] }))).toMatch(/W poddrzewie jest WP \(A.1, A.2\)/);
    expect(wpBlocked(r({ wpKey: 'AC.6', sameCodeAs: 'Kabina' }))).toMatch(/Ten sam kod P1S \(AC.6\) co węzeł nadrzędny „Kabina”/);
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

describe('tabela struktury – zmiany niezapisane komórek', () => {
  it('jedna pozycja na komórkę, wartość z bazy z pierwszej zmiany, powrót do niej usuwa zmianę', () => {
    let p = stageCells(new Map(), [{ rowId: 'po:1', column: 'Wp', value: 'true', previous: 'false' }, { rowId: 'po:1', column: 'Bac', value: '10', previous: '' }]);
    p = stageCells(p, [{ rowId: 'po:1', column: 'Bac', value: '20', previous: '10' }]);
    expect(p.get('po:1|Bac')).toEqual({ rowId: 'po:1', column: 'Bac', value: '20', previous: '' });
    expect(pendingEdits(p)).toEqual([{ rowId: 'po:1', changes: { Wp: 'true', Bac: '20' } }]);
    p = stageCells(p, [{ rowId: 'po:1', column: 'Bac', value: '', previous: '20' }]);
    expect([...p.keys()]).toEqual(['po:1|Wp']);
  });

  it('jeden WP na ścieżce: niezapisany WP przodka albo potomka blokuje, odznaczony – nie', () => {
    const rows = composeRows(server, null, saved);
    expect(wpConflict(rows, 'p1s:x', new Map())).toBeUndefined();
    const parentWp = stageCells(new Map(), [{ rowId: 'po:2', column: 'Wp', value: 'true', previous: 'false' }]);
    expect(wpConflict(rows, 'p1s:x', parentWp)).toBe('B');
    expect(wpConflict(rows, 'po:1', parentWp)).toBe('B');
    expect(wpConflict(rows, 'po:3', parentWp)).toBeUndefined();
    const withSaved = composeRows([...server.filter((r) => r.row.id !== 'p1s:y'), row('p1s:y', 'p1s:x', 'p1s', 'Y', { wp: 'Y.1' })], null, saved);
    expect(wpConflict(withSaved, 'po:2', new Map())).toBe('Y');
    expect(wpConflict(withSaved, 'po:2', stageCells(new Map(), [{ rowId: 'p1s:y', column: 'Wp', value: 'false', previous: 'true' }]))).toBeUndefined();
  });
});

describe('camSummary', () => {
  const label = (v: string) => ({ e1: 'Anna Nowak', e2: 'Jan Kowalski' })[v] ?? v;
  it('lists main CAM and kind CAMs once, comma separated', () => {
    expect(camSummary('e1', ['e2', '', 'E1'], label)).toBe('Anna Nowak, Jan Kowalski');
    expect(camSummary('', ['e2', '', ''], label)).toBe('Jan Kowalski');
    expect(camSummary('', ['', '', ''], label)).toBe('');
  });
});

describe('drzewo – linie i role węzłów', () => {
  it('linie: ostatnie dziecko i pionowe linie przodków', () => {
    // A ( B ( C ), D ), E
    const g = treeGuides([0, 1, 2, 1, 0]);
    expect(g.map((x) => x.last)).toEqual([false, false, true, true, true]);
    expect(g[2]!.through).toEqual([true]); // C: linia poziomu 0 biegnie dalej do D
    expect(g[3]!.through).toEqual([]);
  });
  it('ikony: WP, pod WP, suma, liść', () => {
    const base = row('po:1', null, 'objective', 'A').row;
    expect(nodeRole(base, true, true, false).icon).toBe('package');
    expect(nodeRole({ ...base, inheritedWp: 'V-1' }, false, false, false)).toMatchObject({ tone: 'in-wp', title: 'Wchodzi do WP V-1' });
    expect(nodeRole({ ...base, isVirtual: true }, false, true, false)).toMatchObject({ icon: 'sigma', tone: 'virtual' });
    expect(nodeRole(base, false, false, false).icon).toBe('file');
    expect(nodeRole(base, false, false, true).icon).toBe('sparkle');
  });
});
