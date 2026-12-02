import { useCallback, useEffect, useState, useSyncExternalStore } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { PoNode } from '../../../bridge/contracts/objectives';
import type { Tree } from './tree';

/** Wersja robocza nakładki programu: zapisana (original), bieżąca, historia cofania i ponawiania. */
type Draft = { original: Tree; tree: Tree; past: Tree[]; future: Tree[]; mappingInfo: string };

// Wersje robocze przeżywają przełączanie zakładek ekranu programu (do zapisu albo odrzucenia).
const drafts = new Map<string, Draft>();
const listeners = new Set<() => void>();
const notify = () => listeners.forEach((l) => l());
const MAX_HISTORY = 200;

/** Klucz porównania węzła – to, co zmienia edycja (rodzic, kolejność, nazwa, element CES, P1S). */
const signature = (n: PoNode) => `${n.parentKey ?? ''}|${n.sortOrder}|${n.name}|${n.wbsElement ?? ''}|${n.legacyWbs ?? ''}`;

/** Liczba zmienionych, dodanych i usuniętych węzłów względem zapisanej nakładki. */
export function changeCount(original: Tree, tree: Tree): number {
  const before = new Map(original.map((n) => [n.key, signature(n)]));
  const after = new Map(tree.map((n) => [n.key, signature(n)]));
  let count = 0;
  for (const [key, sig] of after) if (before.get(key) !== sig) count++;
  for (const key of before.keys()) if (!after.has(key)) count++;
  return count;
}

export function useObjectivesDraft(code: string) {
  const draft = useSyncExternalStore(
    (l) => {
      listeners.add(l);
      return () => listeners.delete(l);
    },
    () => drafts.get(code),
  );
  const [loading, setLoading] = useState(!drafts.has(code));
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const result = await bridge().call('Projects.GetObjectives', { code }, { timeoutMs: 120_000 });
      drafts.set(code, { original: result.nodes, tree: result.nodes, past: [], future: [], mappingInfo: result.mappingInfo });
      notify();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  }, [code]);

  useEffect(() => {
    if (!drafts.has(code)) void load();
  }, [code, load]);

  /** Zmiana drzewa z wpisem w historii (cofanie). Ta sama lista – bez wpisu. */
  const apply = useCallback(
    (next: Tree) => {
      const d = drafts.get(code);
      if (!d || next === d.tree) return;
      drafts.set(code, { ...d, tree: next, past: [...d.past, d.tree].slice(-MAX_HISTORY), future: [] });
      notify();
    },
    [code],
  );
  const undo = useCallback(() => {
    const d = drafts.get(code);
    if (!d || d.past.length === 0) return;
    drafts.set(code, { ...d, tree: d.past[d.past.length - 1]!, past: d.past.slice(0, -1), future: [d.tree, ...d.future] });
    notify();
  }, [code]);
  const redo = useCallback(() => {
    const d = drafts.get(code);
    if (!d || d.future.length === 0) return;
    drafts.set(code, { ...d, tree: d.future[0]!, past: [...d.past, d.tree], future: d.future.slice(1) });
    notify();
  }, [code]);
  /** Odrzucenie zmian / po zapisie – ponowny odczyt z bazy (nowe wersje węzłów). */
  const reset = useCallback(async () => {
    drafts.delete(code);
    notify();
    await load();
  }, [code, load]);

  return {
    loading,
    error,
    tree: draft?.tree ?? null,
    original: draft?.original ?? null,
    mappingInfo: draft?.mappingInfo ?? '',
    canUndo: (draft?.past.length ?? 0) > 0,
    canRedo: (draft?.future.length ?? 0) > 0,
    changes: draft ? changeCount(draft.original, draft.tree) : 0,
    apply,
    undo,
    redo,
    reset,
  };
}

/** Program ma niezapisane zmiany nakładki (np. ostrzeżenie przy przejściu do ekranu WPF). */
export function hasUnsavedObjectives(code: string): boolean {
  const d = drafts.get(code);
  return !!d && changeCount(d.original, d.tree) > 0;
}
