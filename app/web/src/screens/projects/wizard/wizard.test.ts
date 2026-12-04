import { describe, expect, it } from 'vitest';
import { virtualNode } from '../objectives/tree';
import { clickSelection, hasErrors, treeSummary, visibleRows } from './wizard';

const tree = [
  virtualNode(-1, null, 'A'),
  { ...virtualNode(-2, -1, 'A.1'), isVirtual: false, wbsElement: 'X-1' },
  { ...virtualNode(-3, -1, 'A.2'), sortOrder: 1, isVirtual: false, wbsElement: 'X-2' },
  { ...virtualNode(-4, null, 'B'), sortOrder: 1 },
];

describe('kreator – edytor nakładki', () => {
  it('ukrywa potomków zwiniętego węzła i liczy dzieci', () => {
    expect(visibleRows(tree, new Set()).map((r) => r.node.name)).toEqual(['A', 'A.1', 'A.2', 'B']);
    const rows = visibleRows(tree, new Set([-1, -4]));
    expect(rows.map((r) => r.node.name)).toEqual(['A', 'B']);
    expect(rows[0]).toMatchObject({ childCount: 2, collapsed: true });
    expect(rows[1]).toMatchObject({ childCount: 0, collapsed: false });
  });

  it('zaznacza jeden, przełącza z Ctrl i zakres z Shift', () => {
    const rows = visibleRows(tree, new Set());
    expect(clickSelection(rows, [-1], -1, -3, false, false)).toEqual([-3]);
    expect(clickSelection(rows, [-1], -1, -3, true, false)).toEqual([-1, -3]);
    expect(clickSelection(rows, [-1, -3], -1, -3, true, false)).toEqual([-1]);
    expect(clickSelection(rows, [-4], -4, -2, false, true)).toEqual([-2, -3, -4]);
  });

  it('podsumowuje nakładkę i wykrywa błędy', () => {
    expect(treeSummary([])).toBe('brak struktury');
    expect(treeSummary(tree)).toBe('2 elementów CES · 2 węzłów wirtualnych');
    expect(hasErrors([{ level: 'warning', message: '', element: null }])).toBe(false);
    expect(hasErrors([{ level: 'error', message: '', element: null }])).toBe(true);
  });
});
