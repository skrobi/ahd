// Okno „Uzupełnij parametry” etapu Weryfikacja programu (docs/pipeline-fazy.md, rozdz. 4.2): wybór źródeł danych i zestawu walutowego
// ACTUALS → zapis do słowników programu „Źródła danych” i „Parametry programu” istniejącym Dictionaries.Save (walidacja, historia).
// Kody słowników i kolumny – C#: ProjectDictionaries (Sources, Settings), ProjectSettings.ActualsAmount (testy: programParams.test.ts).
import type { DictionaryTable, RowInput } from '../../../bridge/contracts/dictionaries';
import type { LookupOption } from '../../../bridge/contracts/structure';

export const SOURCES = 'project-sources';
export const SETTINGS = 'project-settings';
export const ACTUALS_AMOUNT = 'Pole kwoty ACTUALS';

const column = (table: DictionaryTable, name: string) => {
  const i = table.columns.findIndex((c) => c.name === name);
  if (i < 0) throw new Error(`Słownik ${table.name}: brak kolumny „${name}”.`);
  return i;
};
const same = (a: string | null | undefined, b: string | null | undefined) => (a ?? '').toLowerCase() === (b ?? '').toLowerCase();
const input = (r: DictionaryTable['rows'][number]): RowInput => ({ rowId: r.rowId, version: r.version, cells: r.cells });

export type ProgramParams = {
  /** Aktywne definicje źródeł (Administracja) do wyboru. */
  sources: LookupOption[];
  /** Źródła programu ze słownika (także nieaktywne / nieznane definicje – widoczne, by można je odznaczyć). */
  selected: string[];
  currencySets: LookupOption[];
  /** Pole kwoty ACTUALS programu (null – brak wiersza). */
  amount: string | null;
};

/** Stan okna ze słowników programu. */
export function programParams(sources: DictionaryTable, settings: DictionaryTable, currencySets: LookupOption[]): ProgramParams {
  const code = column(sources, 'Definicja źródła');
  const selected = sources.rows.filter((r) => !r.inherited).map((r) => r.cells[code]).filter((v): v is string => !!v);
  const options = [...(sources.lookups[SOURCES] ?? [])];
  for (const s of selected) if (!options.some((o) => same(o.value, s))) options.push({ value: s, label: `${s} (brak aktywnej definicji)` });
  const param = column(settings, 'Parametr');
  const value = column(settings, 'Wartość');
  const amount = settings.rows.find((r) => r.cells[param] === ACTUALS_AMOUNT)?.cells[value] ?? null;
  return { sources: options, selected, currencySets, amount };
}

/** Zapis „Źródła danych”: zostają zaznaczone wiersze (z wersją – kontrola równoczesnej edycji), nowe – dopisane, odznaczone – usunięte. */
export function sourcesSave(table: DictionaryTable, selected: string[]): { rows: RowInput[]; removed: RowInput[] } {
  const code = column(table, 'Definicja źródła');
  const own = table.rows.filter((r) => !r.inherited);
  const kept = own.filter((r) => selected.some((s) => same(s, r.cells[code])));
  const added = selected
    .filter((s) => !own.some((r) => same(s, r.cells[code])))
    .map((s): RowInput => ({ rowId: null, version: null, cells: table.columns.map((_, i) => (i === code ? s : null)) }));
  return { rows: [...kept.map(input), ...added], removed: own.filter((r) => !kept.includes(r)).map(input) };
}

/** Zapis „Parametry programu”: wiersz Pole kwoty ACTUALS ustawiony (zmieniony albo dopisany); pozostałe parametry (np. Przebieg) bez zmian. */
export function settingsSave(table: DictionaryTable, amount: string): { rows: RowInput[]; removed: RowInput[] } {
  const param = column(table, 'Parametr');
  const value = column(table, 'Wartość');
  const own = table.rows.filter((r) => !r.inherited);
  const rows = own.map((r) => (r.cells[param] === ACTUALS_AMOUNT ? { ...input(r), cells: r.cells.map((c, i) => (i === value ? amount : c)) } : input(r)));
  if (!own.some((r) => r.cells[param] === ACTUALS_AMOUNT))
    rows.push({ rowId: null, version: null, cells: table.columns.map((_, i) => (i === param ? ACTUALS_AMOUNT : i === value ? amount : null)) });
  return { rows, removed: [] };
}

/** Czego jeszcze brakuje w oknie (puste – można zapisać). */
export function missing(sources: string[], amount: string | null, currencySets: LookupOption[]): string[] {
  return [
    ...(sources.length === 0 ? ['wybierz co najmniej jedno źródło danych'] : []),
    ...(!amount || !currencySets.some((s) => s.value === amount) ? ['wybierz zestaw walutowy ACTUALS'] : []),
  ];
}
