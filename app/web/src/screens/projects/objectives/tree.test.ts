import { describe, expect, it } from 'vitest';
import type { PoNode } from '../../../bridge/contracts/objectives';
import { addNode, canMove, dropTarget, flatten, group, localIssues, moveNodes, newKey, outdent, removeNodes, shift, tops, virtualNode } from './tree';

// Drzewo testowe:
// A(1)            – wirtualny
//   B(2)
//   C(3)
//     D(4)
// E(5)
// F(6)
const node = (key: number, parentKey: number | null, sortOrder: number, name: string, isVirtual = false): PoNode => ({
  ...virtualNode(key, parentKey, name), sortOrder, isVirtual, wbsElement: isVirtual ? null : `WBS-${name}`,
});
const base: PoNode[] = [node(1, null, 0, 'A', true), node(2, 1, 0, 'B'), node(3, 1, 1, 'C'), node(4, 3, 0, 'D'), node(5, null, 1, 'E'), node(6, null, 2, 'F')];
const shape = (tree: readonly PoNode[]) => flatten(tree).map(({ node: n, depth }) => `${'.'.repeat(depth)}${n.name}`).join(' ');

describe('drzewo Performance Objectives', () => {
  it('kolejność drzewa i węzły najwyższe zaznaczenia', () => {
    expect(shape(base)).toBe('A .B .C ..D E F');
    expect(tops(base, [4, 3, 6])).toEqual([3, 6]);   // D przenosi się z C
  });

  it('przeniesienie przed / za / do środka w dowolne miejsce', () => {
    const before = dropTarget(base, [6], { kind: 'before', targetKey: 3 });
    expect(shape(moveNodes(base, [6], before.parentKey, before.index))).toBe('A .B .F .C ..D E');
    const after = dropTarget(base, [2], { kind: 'after', targetKey: 5 });
    expect(shape(moveNodes(base, [2], after.parentKey, after.index))).toBe('A .C ..D E B F');
    const inside = dropTarget(base, [5, 6], { kind: 'inside', targetKey: 4 });
    expect(shape(moveNodes(base, [5, 6], inside.parentKey, inside.index))).toBe('A .B .C ..D ...E ...F');
    const root = dropTarget(base, [4], { kind: 'root-end' });
    expect(shape(moveNodes(base, [4], root.parentKey, root.index))).toBe('A .B .C E F D');
  });

  it('nie przenosi pod siebie ani pod potomka; oryginał bez zmian', () => {
    expect(canMove(base, [1], 4)).toBe(false);
    expect(moveNodes(base, [1], 4, 0)).toBe(base);
    expect(shape(base)).toBe('A .B .C ..D E F');
  });

  it('kolejność rodzeństwa bez przerw po przeniesieniu', () => {
    const moved = moveNodes(base, [2], null, 0);
    expect(moved.filter((n) => n.parentKey === null).map((n) => n.sortOrder).sort()).toEqual([0, 1, 2, 3]);
    expect(moved.find((n) => n.key === 3)!.sortOrder).toBe(0);
  });

  it('wyżej / niżej / na początek / na koniec – także kilka naraz', () => {
    expect(shape(shift(base, [6], -1))).toBe('A .B .C ..D F E');
    expect(shape(shift(base, [5, 6], 'first'))).toBe('E F A .B .C ..D');
    expect(shape(shift(base, [2], 1))).toBe('A .C ..D .B E F');
    expect(shape(shift(base, [1], 'last'))).toBe('E F A .B .C ..D');
  });

  it('grupowanie w nowy węzeł wirtualny w miejscu pierwszego zaznaczonego', () => {
    const { tree, groupKey } = group(base, [5, 6], 'Kabina');
    expect(shape(tree)).toBe('A .B .C ..D Kabina .E .F');
    expect(tree.find((n) => n.key === groupKey)!.isVirtual).toBe(true);
    // zaznaczenie z różnych poziomów – grupa w miejscu pierwszego (B)
    expect(shape(group(base, [2, 5], 'G').tree)).toBe('A .G ..B ..E .C ..D F');
  });

  it('usunięcie węzła – dzieci zajmują jego miejsce; poziom wyżej', () => {
    expect(shape(removeNodes(base, [1]))).toBe('B C .D E F');
    expect(shape(outdent(base, [4]))).toBe('A .B .C .D E F');
    expect(shape(outdent(base, [2]))).toBe('A .C ..D B E F');
  });

  it('nowy węzeł wirtualny na pozycji; nowe klucze ujemne', () => {
    const key = newKey(base);
    expect(key).toBeLessThan(0);
    expect(shape(addNode(base, virtualNode(key, 1, 'Nowy'), 1))).toBe('A .B .Nowy .C ..D E F');
  });

  it('kontrole lokalne: pusta nazwa, brak i duplikat elementu CES', () => {
    const tree = [...base, { ...node(7, null, 3, 'X'), wbsElement: 'wbs-b' }, { ...node(8, null, 4, ''), wbsElement: null }];
    expect(localIssues(tree).map((i) => i.message)).toEqual([
      'Element CES wbs-b występuje w nakładce więcej niż raz',
      'Węzeł bez nazwy',
      'Element CES bez WBS element',
    ]);
  });
});
