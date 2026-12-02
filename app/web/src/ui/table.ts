// Logika tabel niezależna od widoku: sortowanie, wyszukiwanie, filtry, stronicowanie (testy: table.test.ts).

export type SortDirection = 'asc' | 'desc';
export type SortState = { key: string; direction: SortDirection } | null;
export type SortValue = string | number | boolean | Date | null | undefined;

const collator = new Intl.Collator('pl', { numeric: true, sensitivity: 'base' });

/** Porównanie wartości: puste zawsze na końcu, tekst po polsku (ą, ł…) z liczbami naturalnie (Import 2 < Import 10). */
export function compareValues(a: SortValue, b: SortValue): number {
  const emptyA = a === null || a === undefined || a === '';
  const emptyB = b === null || b === undefined || b === '';
  if (emptyA || emptyB) return emptyA === emptyB ? 0 : emptyA ? 1 : -1;
  if (a instanceof Date && b instanceof Date) return a.getTime() - b.getTime();
  if (typeof a === 'number' && typeof b === 'number') return a - b;
  if (typeof a === 'boolean' && typeof b === 'boolean') return Number(a) - Number(b);
  return collator.compare(String(a), String(b));
}

/** Sortowanie stabilne (kopia); puste wartości na końcu niezależnie od kierunku. */
export function sortRows<T>(rows: readonly T[], value: ((row: T) => SortValue) | undefined, direction: SortDirection): T[] {
  if (!value) return [...rows];
  const sign = direction === 'asc' ? 1 : -1;
  return rows
    .map((row, index) => ({ row, index, key: value(row) }))
    .sort((x, y) => {
      const emptyX = x.key === null || x.key === undefined || x.key === '';
      const emptyY = y.key === null || y.key === undefined || y.key === '';
      if (emptyX !== emptyY) return emptyX ? 1 : -1;
      return compareValues(x.key, y.key) * sign || x.index - y.index;
    })
    .map((entry) => entry.row);
}

/** Normalizacja do wyszukiwania: bez wielkości liter i polskich znaków („łódź” = „LODZ”). */
export function normalizeText(text: string): string {
  return text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .replace(/ł/g, 'l')
    .replace(/Ł/g, 'L')
    .toLowerCase()
    .trim();
}

/** Wyszukiwanie: każde słowo zapytania musi wystąpić w którymś z pól wiersza. */
export function searchRows<T>(rows: readonly T[], query: string, fields: (row: T) => Array<string | number | null | undefined>): T[] {
  const words = normalizeText(query).split(/\s+/).filter(Boolean);
  if (words.length === 0) return [...rows];
  return rows.filter((row) => {
    const haystack = normalizeText(fields(row).filter((v) => v !== null && v !== undefined).join(' '));
    return words.every((word) => haystack.includes(word));
  });
}

/** Filtry wielokrotnego wyboru: pusta lista = bez ograniczenia; w grupie – OR, między grupami – AND. */
export function filterRows<T>(rows: readonly T[], selected: Record<string, readonly string[]>, value: (row: T, key: string) => string): T[] {
  const active = Object.entries(selected).filter(([, values]) => values.length > 0);
  if (active.length === 0) return [...rows];
  return rows.filter((row) => active.every(([key, values]) => values.includes(value(row, key))));
}

/** Liczności wartości (licznik przy filtrze). */
export function countBy<T>(rows: readonly T[], value: (row: T) => string): Record<string, number> {
  const counts: Record<string, number> = {};
  for (const row of rows) {
    const key = value(row);
    counts[key] = (counts[key] ?? 0) + 1;
  }
  return counts;
}

export type Page<T> = { rows: T[]; page: number; pageCount: number; total: number; from: number; to: number };

/** Strona (numeracja od 1); strona spoza zakresu – najbliższa istniejąca. */
export function paginate<T>(rows: readonly T[], page: number, pageSize: number): Page<T> {
  const total = rows.length;
  const pageCount = Math.max(1, Math.ceil(total / pageSize));
  const current = Math.min(Math.max(1, Math.floor(page) || 1), pageCount);
  const start = (current - 1) * pageSize;
  const slice = rows.slice(start, start + pageSize);
  return { rows: slice, page: current, pageCount, total, from: total === 0 ? 0 : start + 1, to: start + slice.length };
}
