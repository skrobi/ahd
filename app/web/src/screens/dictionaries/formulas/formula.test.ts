import { describe, expect, it } from 'vitest';
import type { CasFormulas } from '../../../bridge/contracts/dictionaries';
import { backspace, cellTokens, defaultFormula, del, draftOf, groupFormulas, insert, label, move, moveCursor, palette, removeAt, setCell, toChanges } from './formula';

const data: CasFormulas = {
  pools: [{ id: 1, name: 'Fringe', isFccom: false }, { id: 2, name: 'Overhead', isFccom: false }],
  groups: [{ id: 10, name: 'ENG', description: '', cells: [{ pool: 1, tokens: ['base', '*', 'r:1'], readable: '', problem: null }] }],
  message: '',
};

describe('formuły narzutów – klocki', () => {
  it('wstawianie przy kursorze i w miejscu upuszczenia, usuwanie, Backspace / Delete', () => {
    let d = draftOf(['base']);
    d = insert(d, '*');
    d = insert(d, 'r:1');
    expect(d).toEqual({ tokens: ['base', '*', 'r:1'], cursor: 3 });
    d = insert(d, '(', 0);
    expect(d.cursor).toBe(1);
    d = backspace(d);
    expect(d.tokens).toEqual(['base', '*', 'r:1']);
    d = del(moveCursor(d, 1));
    expect(d).toEqual({ tokens: ['base', 'r:1'], cursor: 1 });
    expect(removeAt(d, 5)).toBe(d);
    expect(moveCursor(d, 99).cursor).toBe(2);
  });

  it('przeciąganie klocka jak CasFormulaDraft.Move', () => {
    const d = draftOf(['a', 'b', 'c']);
    expect(move(d, 0, 3)).toEqual({ tokens: ['b', 'c', 'a'], cursor: 3 });
    expect(move(d, 2, 0)).toEqual({ tokens: ['c', 'a', 'b'], cursor: 1 });
  });

  it('etykiety i paleta: własny narzut nieaktywny, własny wskaźnik pierwszy', () => {
    const names = new Map([[1, 'Fringe']]);
    expect(defaultFormula(1).map((t) => label(t, names))).toEqual(['Base cost elements', '×', 'wsk. Fringe']);
    expect(label('p:7', names)).toBe('(kategoria usunięta)');
    const p = palette(data.pools, 2);
    expect(p.pools.find((b) => b.token === 'p:2')!.enabled).toBe(false);
    expect(p.rates[0]!.token).toBe('r:2');
  });

  it('zmiany macierzy: nowa formuła, odznaczenie, powrót do zapisanej', () => {
    let changes = setCell(data, new Map(), 10, 2, ['base']);
    changes = setCell(data, changes, 10, 1, null);
    expect(cellTokens(data, changes, 10, 1)).toBeNull();
    expect(groupFormulas(data, changes, 10)).toEqual([{ pool: 2, tokens: ['base'] }]);
    expect(toChanges(changes)).toEqual([{ group: 10, pool: 2, tokens: ['base'] }, { group: 10, pool: 1, tokens: null }]);
    changes = setCell(data, changes, 10, 1, ['base', '*', 'r:1']);
    expect(changes.size).toBe(1);
  });
});
