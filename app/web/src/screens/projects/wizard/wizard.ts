import type { ObjectivesIssue, PoNode } from '../../../bridge/contracts/objectives';
import { children, flatten, type Tree } from '../objectives/tree';

/** Kroki kreatora (jak WizardViewModel WPF). */
export const STEPS = ['Podstawowe', 'Performance Objectives', 'Słowniki programu', 'Foldery', 'Podsumowanie'] as const;

export type EditorRow = { node: PoNode; depth: number; childCount: number; collapsed: boolean };

/** Wiersze widoczne w edytorze nakładki: drzewo w kolejności, bez potomków zwiniętych węzłów. */
export function visibleRows(tree: Tree, collapsed: ReadonlySet<number>): EditorRow[] {
  const rows: EditorRow[] = [];
  let hiddenBelow = Number.MAX_SAFE_INTEGER;
  for (const { node, depth } of flatten(tree)) {
    if (depth > hiddenBelow) continue;
    const childCount = children(tree, node.key).length;
    const isCollapsed = collapsed.has(node.key) && childCount > 0;
    hiddenBelow = isCollapsed ? depth : Number.MAX_SAFE_INTEGER;
    rows.push({ node, depth, childCount, collapsed: isCollapsed });
  }
  return rows;
}

/** Zaznaczenie po kliknięciu: Ctrl – przełączenie, Shift – zakres od kotwicy (w kolejności widocznych wierszy), inaczej – jeden. */
export function clickSelection(rows: EditorRow[], selected: number[], anchor: number | null, key: number, ctrl: boolean, shiftKey: boolean): number[] {
  if (shiftKey && anchor != null) {
    const a = rows.findIndex((r) => r.node.key === anchor);
    const b = rows.findIndex((r) => r.node.key === key);
    if (a >= 0 && b >= 0) return rows.slice(Math.min(a, b), Math.max(a, b) + 1).map((r) => r.node.key);
  }
  if (ctrl) return selected.includes(key) ? selected.filter((k) => k !== key) : [...selected, key];
  return [key];
}

/** Podsumowanie nakładki nad tabelą (jak PoEditorViewModel.Summary). */
export function treeSummary(tree: Tree): string {
  if (tree.length === 0) return 'brak struktury';
  const elements = tree.filter((n) => !n.isVirtual).length;
  return `${elements} elementów CES · ${tree.length - elements} węzłów wirtualnych`;
}

/** Czy wśród problemów jest ERROR (blokuje „Dalej” / „Utwórz program”). */
export const hasErrors = (issues: ObjectivesIssue[] | null | undefined) => !!issues?.some((i) => i.level === 'error');

/** Kwota z dwoma miejscami (BAC HOURS, BAC MATERIAL – jak N2 w WPF). */
export const n2 = (v: number) => v.toLocaleString('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
