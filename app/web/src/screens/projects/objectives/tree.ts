// Drzewo nakładki Performance Objectives w edycji – operacje bez Reacta (testy: tree.test.ts). Węzły jak PoNode (C#):
// rodzic (parentKey), kolejność rodzeństwa (sortOrder 0..n). Każda operacja zwraca NOWĄ listę (historia cofania).
import type { PoNode } from '../../../bridge/contracts/objectives';

export type Tree = readonly PoNode[];

/** Dzieci węzła (null – korzeń) w kolejności. */
export function children(tree: Tree, parentKey: number | null): PoNode[] {
  return tree.filter((n) => (n.parentKey ?? null) === parentKey).sort((a, b) => a.sortOrder - b.sortOrder);
}

/** Węzły w kolejności drzewa (w głąb) z głębokością. */
export function flatten(tree: Tree): Array<{ node: PoNode; depth: number }> {
  const byParent = new Map<number | null, PoNode[]>();
  for (const n of tree) {
    const key = n.parentKey ?? null;
    const list = byParent.get(key) ?? [];
    list.push(n);
    byParent.set(key, list);
  }
  for (const list of byParent.values()) list.sort((a, b) => a.sortOrder - b.sortOrder);
  const result: Array<{ node: PoNode; depth: number }> = [];
  const walk = (parent: number | null, depth: number) => {
    for (const child of byParent.get(parent) ?? []) {
      result.push({ node: child, depth });
      walk(child.key, depth + 1);
    }
  };
  walk(null, 0);
  return result;
}

/** Klucz węzła i wszystkich potomków. */
export function subtreeKeys(tree: Tree, key: number): Set<number> {
  const result = new Set<number>([key]);
  let added = true;
  while (added) {
    added = false;
    for (const n of tree)
      if (n.parentKey != null && result.has(n.parentKey) && !result.has(n.key)) {
        result.add(n.key);
        added = true;
      }
  }
  return result;
}

/** Zaznaczone bez potomków innych zaznaczonych (przenoszą się z przodkiem), w kolejności drzewa. */
export function tops(tree: Tree, keys: Iterable<number>): number[] {
  const set = new Set(keys);
  const byKey = new Map(tree.map((n) => [n.key, n]));
  const underOther = (n: PoNode) => {
    for (let p = n.parentKey; p != null; p = byKey.get(p)?.parentKey ?? null) if (set.has(p)) return true;
    return false;
  };
  return flatten(tree)
    .map((x) => x.node)
    .filter((n) => set.has(n.key) && !underOther(n))
    .map((n) => n.key);
}

/** Czy węzły można przenieść pod rodzica (nie pod siebie ani pod swojego potomka). */
export function canMove(tree: Tree, keys: Iterable<number>, parentKey: number | null): boolean {
  if (parentKey == null) return true;
  for (const key of keys) if (subtreeKeys(tree, key).has(parentKey)) return false;
  return true;
}

/** Ponumerowanie rodzeństwa 0..n w podanej kolejności. */
function order(tree: PoNode[], parentKey: number | null, keys: number[]): void {
  const byKey = new Map(tree.map((n) => [n.key, n]));
  keys.forEach((key, i) => {
    const n = byKey.get(key)!;
    n.parentKey = parentKey;
    n.sortOrder = i;
  });
}

const clone = (tree: Tree): PoNode[] => tree.map((n) => ({ ...n }));

/**
 * Przenosi węzły (z poddrzewami) pod rodzica na pozycję index (wśród jego dzieci PO usunięciu przenoszonych; poza zakresem –
 * na koniec), zachowując kolejność drzewa zaznaczonych. Niedozwolone (pod siebie) – drzewo bez zmian.
 */
export function moveNodes(tree: Tree, keys: Iterable<number>, parentKey: number | null, index: number): Tree {
  const moving = tops(tree, keys);
  if (moving.length === 0 || !canMove(tree, moving, parentKey)) return tree;
  const next = clone(tree);
  const movingSet = new Set(moving);
  // Rodzeństwo opuszczane przez przenoszone – bez przerw w numeracji.
  const oldParents = new Set(next.filter((n) => movingSet.has(n.key)).map((n) => n.parentKey ?? null));
  const target = children(next, parentKey).filter((n) => !movingSet.has(n.key)).map((n) => n.key);
  const at = Math.max(0, Math.min(index, target.length));
  target.splice(at, 0, ...moving);
  order(next, parentKey, target);
  for (const p of oldParents) if (p !== parentKey) order(next, p, children(next, p).map((n) => n.key));
  return next;
}

/** Przeniesienie przed / za węzeł (to samo rodzeństwo) albo do środka (na koniec jego dzieci) – miejsce upuszczenia. */
export type DropPosition = { kind: 'before' | 'after' | 'inside'; targetKey: number } | { kind: 'root-end' };

/** Rodzic i indeks dla miejsca upuszczenia (indeks wśród dzieci po wyjęciu przenoszonych). */
export function dropTarget(tree: Tree, keys: Iterable<number>, drop: DropPosition): { parentKey: number | null; index: number } {
  const moving = new Set(tops(tree, keys));
  if (drop.kind === 'root-end') return { parentKey: null, index: Number.MAX_SAFE_INTEGER };
  if (drop.kind === 'inside') return { parentKey: drop.targetKey, index: Number.MAX_SAFE_INTEGER };
  const target = tree.find((n) => n.key === drop.targetKey);
  if (!target) return { parentKey: null, index: Number.MAX_SAFE_INTEGER };
  const parentKey = target.parentKey ?? null;
  const siblings = children(tree, parentKey).filter((n) => !moving.has(n.key));
  const i = siblings.findIndex((n) => n.key === target.key);
  return { parentKey, index: drop.kind === 'before' ? i : i + 1 };
}

/** Wyżej (-1) / niżej (+1) wśród rodzeństwa albo na początek / koniec – dla zaznaczonych węzłów razem. */
export function shift(tree: Tree, keys: Iterable<number>, direction: -1 | 1 | 'first' | 'last'): Tree {
  const moving = tops(tree, keys);
  if (moving.length === 0) return tree;
  const first = tree.find((n) => n.key === moving[0])!;
  const parentKey = first.parentKey ?? null;
  // Tylko węzły z tego samego rodzica co pierwszy (przesunięcie dotyczy jednego rodzeństwa).
  const same = moving.filter((k) => (tree.find((n) => n.key === k)!.parentKey ?? null) === parentKey);
  const siblings = children(tree, parentKey).map((n) => n.key);
  const rest = siblings.filter((k) => !same.includes(k));
  let index: number;
  if (direction === 'first') index = 0;
  else if (direction === 'last') index = rest.length;
  else {
    const firstIndex = siblings.indexOf(same[0]!);
    const before = siblings.slice(0, firstIndex).filter((k) => !same.includes(k)).length;
    index = Math.max(0, Math.min(rest.length, before + direction));
  }
  return moveNodes(tree, same, parentKey, index);
}

/** Następny klucz nowego węzła (ujemny – jak PoTree.NewKey). */
export function newKey(tree: Tree): number {
  return Math.min(-1, ...tree.map((n) => n.key)) - 1;
}

export function virtualNode(key: number, parentKey: number | null, name: string): PoNode {
  return {
    key, nodeId: null, version: null, parentKey, sortOrder: 0, level: 1, isVirtual: true, projectDefinition: null, wbsElement: null, name,
    personResponsible: null, profitCenter: null, legacyWbs: null, performanceObligation: null, sacObjNumber: null, isStatistical: false, isAcctAsstElement: false,
  };
}

/** Nowy węzeł (wirtualny albo element CES) pod rodzicem na pozycji index (domyślnie – na końcu). */
export function addNode(tree: Tree, node: PoNode, index = Number.MAX_SAFE_INTEGER): Tree {
  return moveNodes([...clone(tree), { ...node, sortOrder: Number.MAX_SAFE_INTEGER }], [node.key], node.parentKey ?? null, index);
}

/**
 * Grupuje zaznaczone w nowy węzeł wirtualny: grupa w miejscu pierwszego zaznaczonego (ten sam rodzic, ta sama pozycja),
 * zaznaczone (z poddrzewami) jako jej dzieci w kolejności drzewa. Zwraca drzewo i klucz grupy (null – nic do grupowania).
 */
export function group(tree: Tree, keys: Iterable<number>, name: string): { tree: Tree; groupKey: number | null } {
  const moving = tops(tree, keys);
  if (moving.length === 0) return { tree, groupKey: null };
  const first = tree.find((n) => n.key === moving[0])!;
  const parentKey = first.parentKey ?? null;
  const index = children(tree, parentKey).filter((n) => n.key === first.key || !moving.includes(n.key)).findIndex((n) => n.key === first.key);
  const key = newKey(tree);
  let next = addNode(tree, virtualNode(key, parentKey, name), index);
  next = moveNodes(next, moving, key, 0);
  return { tree: next, groupKey: key };
}

/** Rozgrupowanie: dzieci węzła zajmują jego miejsce, węzeł znika (jak usuwanie węzła w C#). */
export function removeNodes(tree: Tree, keys: Iterable<number>): Tree {
  let next: Tree = tree;
  for (const key of keys) {
    const node = next.find((n) => n.key === key);
    if (!node) continue;
    const parentKey = node.parentKey ?? null;
    const siblings = children(next, parentKey).map((n) => n.key);
    const at = siblings.indexOf(key);
    const kids = children(next, key).map((n) => n.key);
    const copy = clone(next).filter((n) => n.key !== key);
    siblings.splice(at, 1, ...kids);
    order(copy, parentKey, siblings);
    next = copy;
  }
  return next;
}

/** Poziom wyżej: węzeł za swoim rodzicem (z poddrzewem). */
export function outdent(tree: Tree, keys: Iterable<number>): Tree {
  let next: Tree = tree;
  for (const key of tops(tree, keys)) {
    const node = next.find((n) => n.key === key);
    if (!node || node.parentKey == null) continue;
    const parent = next.find((n) => n.key === node.parentKey)!;
    const grand = parent.parentKey ?? null;
    const index = children(next, grand).findIndex((n) => n.key === parent.key) + 1;
    next = moveNodes(next, [key], grand, index);
  }
  return next;
}

/** Zmiana pola węzła (nazwa, element CES, P1S). */
export function updateNode(tree: Tree, key: number, patch: Partial<Pick<PoNode, 'name' | 'wbsElement' | 'legacyWbs'>>): Tree {
  return tree.map((n) => (n.key === key ? { ...n, ...patch } : n));
}

/** Kontrola na ekranie przed wysłaniem (C# sprawdza ponownie): duplikaty elementów CES, puste nazwy. */
export function localIssues(tree: Tree): Array<{ key: number; message: string }> {
  const issues: Array<{ key: number; message: string }> = [];
  const seen = new Map<string, number>();
  for (const n of tree) {
    if (!n.name.trim()) issues.push({ key: n.key, message: 'Węzeł bez nazwy' });
    if (!n.isVirtual) {
      const wbs = n.wbsElement?.trim().toUpperCase();
      if (!wbs) issues.push({ key: n.key, message: 'Element CES bez WBS element' });
      else if (seen.has(wbs)) issues.push({ key: n.key, message: `Element CES ${n.wbsElement} występuje w nakładce więcej niż raz` });
      else seen.set(wbs, n.key);
    }
  }
  return issues;
}
