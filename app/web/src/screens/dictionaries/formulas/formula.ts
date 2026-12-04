// Formuły narzutów CAS – logika ekranu bez Reacta (testy: formula.test.ts): klocki formuły z kursorem wstawiania (jak CasFormulaDraft
// w C#), etykiety i paleta klocków, zmiany macierzy do zapisu. Poprawność formuły, zapętlenia i formuła do czytania – C#
// (CasFormulas.Check), nie powielane tutaj.
import type { CasChange, CasFormulas, CasPool, CasToken } from '../../../bridge/contracts/dictionaries';

export const BASE = 'Base cost elements';

export type BlockKind = 'cost' | 'pool' | 'rate' | 'operator';

export type Draft = { tokens: CasToken[]; cursor: number };

const clamp = (v: number, min: number, max: number) => Math.max(min, Math.min(max, v));

export const draftOf = (tokens: CasToken[]): Draft => ({ tokens: [...tokens], cursor: tokens.length });
export const moveCursor = (d: Draft, position: number): Draft => ({ ...d, cursor: clamp(position, 0, d.tokens.length) });

/** Wstawienie klocka w pozycji (domyślnie – kursor); kursor za wstawionym klockiem. */
export function insert(d: Draft, token: CasToken, at?: number): Draft {
  const position = clamp(at ?? d.cursor, 0, d.tokens.length);
  return { tokens: [...d.tokens.slice(0, position), token, ...d.tokens.slice(position)], cursor: position + 1 };
}

export function removeAt(d: Draft, index: number): Draft {
  if (index < 0 || index >= d.tokens.length) return d;
  return { tokens: d.tokens.filter((_, i) => i !== index), cursor: d.cursor > index ? d.cursor - 1 : d.cursor };
}

export const backspace = (d: Draft) => removeAt(d, d.cursor - 1);
export const del = (d: Draft) => removeAt(d, d.cursor);

/** Przeniesienie klocka (przeciągnięcie): to – pozycja wstawienia liczona przed usunięciem (0..długość). */
export function move(d: Draft, from: number, to: number): Draft {
  if (from < 0 || from >= d.tokens.length) return d;
  let target = clamp(to, 0, d.tokens.length);
  const tokens = [...d.tokens];
  const [token] = tokens.splice(from, 1);
  if (target > from) target--;
  tokens.splice(target, 0, token!);
  return { tokens, cursor: target + 1 };
}

/** Formuła domyślna puli: koszt bazowy × wskaźnik puli (jak CasFormula.Default). */
export const defaultFormula = (pool: number): CasToken[] => ['base', '*', `r:${pool}`];

const poolId = (token: CasToken) => Number(token.slice(2));

export function kindOf(token: CasToken): BlockKind {
  if (token === 'base') return 'cost';
  if (token.startsWith('p:')) return 'pool';
  if (token.startsWith('r:')) return 'rate';
  return 'operator';
}

const symbols: Record<string, string> = { '*': '×', '/': '÷', '-': '−', '+': '+', '(': '(', ')': ')' };

/** Etykieta klocka: nazwa puli, „wsk. <pula>”, symbole działań. */
export function label(token: CasToken, names: Map<number, string>): string {
  const name = (id: number) => names.get(id) ?? '(kategoria usunięta)';
  switch (kindOf(token)) {
    case 'cost':
      return BASE;
    case 'pool':
      return name(poolId(token));
    case 'rate':
      return `wsk. ${name(poolId(token))}`;
    default:
      return symbols[token] ?? token;
  }
}

export type PaletteBlock = { token: CasToken; label: string; kind: BlockKind; enabled: boolean; tip: string };

/** Paleta jak okno WPF: koszt bazowy; narzuty pul (własna – nieaktywna); wskaźniki (własny pierwszy); działania i nawiasy. */
export function palette(pools: CasPool[], pool: number) {
  return {
    cost: [{ token: 'base', label: BASE, kind: 'cost', enabled: true, tip: 'Koszt bazowy kolumny raportu (okres albo rok)' }] as PaletteBlock[],
    pools: pools.map<PaletteBlock>((p) => ({
      token: `p:${p.id}`, label: p.name, kind: 'pool', enabled: p.id !== pool,
      tip: p.id === pool ? 'Narzut tej kategorii – nie może wejść do własnej formuły' : `Narzut kategorii ${p.name} w tym samym wierszu`,
    })),
    rates: [...pools]
      .sort((a, b) => (a.id === pool ? -1 : b.id === pool ? 1 : 0))
      .map<PaletteBlock>((p) => ({ token: `r:${p.id}`, label: `wsk. ${p.name}`, kind: 'rate', enabled: true, tip: `Wskaźnik kategorii ${p.name} z wiersza wskaźników (słownik „Wskaźniki narzutu CAS”)` })),
    operators: ['+', '-', '*', '/', '(', ')'].map<PaletteBlock>((t) => ({ token: t, label: symbols[t]!, kind: 'operator', enabled: true, tip: '' })),
  };
}

// ---------- macierz: zmiany do zapisu ----------

export type Changes = Map<string, CasToken[] | null>;
export const changeKey = (group: number, pool: number) => `${group}|${pool}`;

/** Klocki pola po zmianach (null – pula nienaliczana). */
export function cellTokens(data: CasFormulas, changes: Changes, group: number, pool: number): CasToken[] | null {
  const key = changeKey(group, pool);
  if (changes.has(key)) return changes.get(key)!;
  return data.groups.find((g) => g.id === group)?.cells.find((c) => c.pool === pool)?.tokens ?? null;
}

/** Formuły grupy po zmianach (do CasFormulas.Check – zapętlenia w grupie). */
export function groupFormulas(data: CasFormulas, changes: Changes, group: number, override?: { pool: number; tokens: CasToken[] | null }) {
  return data.pools
    .map((p) => ({ pool: p.id, tokens: override && override.pool === p.id ? override.tokens : cellTokens(data, changes, group, p.id) }))
    .filter((f) => f.tokens !== null);
}

/** Zmiana pola; powrót do stanu z bazy – zmiana znika. */
export function setCell(data: CasFormulas, changes: Changes, group: number, pool: number, tokens: CasToken[] | null): Changes {
  const next = new Map(changes);
  const saved = data.groups.find((g) => g.id === group)?.cells.find((c) => c.pool === pool)?.tokens ?? null;
  const same = saved === null || tokens === null ? saved === tokens : saved.join(' ') === tokens.join(' ');
  if (same) next.delete(changeKey(group, pool));
  else next.set(changeKey(group, pool), tokens);
  return next;
}

export const toChanges = (changes: Changes): CasChange[] =>
  [...changes].map(([key, tokens]) => {
    const [group, pool] = key.split('|').map(Number);
    return { group: group!, pool: pool!, tokens };
  });
