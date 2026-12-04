import type {
  CellResult, DictionaryAction, DictionaryColumn, DictionaryGroup, DictionaryListItem, DictionaryPreview, DictionaryRow, DictionaryTable, HistoryItem, RowInput,
  SaveResult,
} from '../contracts/dictionaries';
import { sourceOptions } from './administrationMocks';
import type { LookupOption } from '../contracts/structure';
import { MockError, type MockHandler } from './mockTransport';

// Słowniki – atrapa C# (DictionaryApi, MasterDataApi, ProjectDictionaryScope): kilka słowników globalnych i programu, proste sprawdzanie
// komórek (wymagane, liczba, data, pozycja z listy). Reguły walidacji naprawdę są w C# (DictionaryCells, DictionarySpec).

type Dict = {
  code: string; name: string; description: string; group: DictionaryGroup; actions: DictionaryAction[];
  columns: DictionaryColumn[]; rows: DictionaryRow[]; lastChange: string | null;
};

const c = (name: string, extra: Partial<DictionaryColumn> = {}): DictionaryColumn => ({ name, type: 'text', key: false, required: false, choices: null, lookup: null, note: `${name} – opis kolumny`, ...extra });
let nextId = 1000;
const r = (cells: (string | null)[], inherited = false): DictionaryRow => ({ rowId: nextId++, version: 1, cells, inherited, problems: [] });

const persons: LookupOption[] = [
  { value: 'e100231', label: 'Anna Nowak' }, { value: 'e100877', label: 'Jan Kowalski' }, { value: 'e101002', label: 'Ewa Wiśniewska' },
  { value: 'e101455', label: 'Piotr Zieliński' }, { value: 'e102310', label: 'Katarzyna Lewandowska' },
];
const currencySets: LookupOption[] = [
  { value: 'ValueObjCrcy', label: 'ObjectCurrency / ValueObjCrcy – waluta obiektu (PLN)' },
  { value: 'ValueRepCur', label: 'ReportCurrency / ValueRepCur – waluta raportu' },
];
const lookups: Record<string, LookupOption[]> = {
  persons,
  get 'project-sources'() {
    return sourceOptions();
  },
  'project-settings': [...currencySets, { value: 'PAF-STD', label: 'PAF-STD (przebieg; domyślny dla: CAS)' }],
  // „Wartość” według „Parametr” (C#: ProjectService.Lookups, DictColumn.DependentKey).
  'project-settings|Pole kwoty ACTUALS': currencySets,
  'project-settings|Przebieg': [{ value: 'PAF-STD', label: 'PAF-STD (przebieg; domyślny dla: CAS)' }],
  'cas-burden-groups': [{ value: 'ENG', label: 'Inżynieria' }, { value: 'MFG', label: 'Produkcja' }, { value: 'G&A', label: 'G&A' }],
};

const global: Dict[] = [
  {
    code: 'persons', name: 'Osoby', description: 'Pracownicy – CAM, właściciele WP, odbiorcy raportów.', group: 'global', actions: ['hr'], lastChange: '2026-11-28 14:02 · e100231',
    columns: [c('USRID', { key: true, required: true }), c('Imię i nazwisko', { required: true }), c('E-mail'), c('Dział'), c('Aktywny', { type: 'boolean' })],
    rows: persons.map((p, i) => r([p.value, p.label, `${p.value}@pzl.example`, ['ENG', 'MFG', 'G&A'][i % 3]!, 'tak'])),
  },
  {
    code: 'cost-category', name: 'Cost Category', description: 'Kategorie kosztów – mapowanie elementów kosztowych.', group: 'global', actions: ['actuals'], lastChange: '2026-11-20 09:41 · e100877',
    columns: [c('Element kosztowy', { key: true, required: true }), c('Kategoria', { type: 'choice', required: true, choices: ['LABOR', 'MATERIAL', 'ODC', 'SUBCONTRACT'] }), c('Opis')],
    rows: [r(['400100', 'LABOR', 'Wynagrodzenia']), r(['400200', 'MATERIAL', 'Materiały bezpośrednie']), r(['400350', 'ODC', 'Podróże']), r(['400900', 'SUBCONTRACT', null])],
  },
  {
    code: 'cas-pools', name: 'Pule narzutów CAS', description: 'Pule kosztów pośrednich i ich grupy.', group: 'global', actions: ['formulas'], lastChange: null,
    columns: [c('Pula', { key: true, required: true }), c('Grupa', { lookup: 'cas-burden-groups', required: true }), c('Stawka', { type: 'decimal', required: true }), c('Od', { type: 'date' })],
    rows: [r(['OH-ENG', 'ENG', '42,5', '2026-01-01']), r(['OH-MFG', 'MFG', '38,25', '2026-01-01']), r(['GA', 'G&A', '12', null])],
  },
];

const project = (code: string): Dict[] => [
  {
    code: 'wp-cam', name: 'WP i CAM', description: 'Work Package i odpowiedzialny CAM.', group: 'dictionaries', actions: [], lastChange: '2026-11-30 16:20 · e100231',
    columns: [c('WP', { key: true, required: true }), c('CAM', { lookup: 'persons', required: true }), c('Opis')],
    rows: [r([`${code}-WP-01`, 'e100231', 'Projekt kabiny']), r([`${code}-WP-02`, 'e100877', 'Integracja awioniki']), r([`${code}-WP-03`, null, 'Testy'])],
  },
  {
    code: 'cost-category', name: 'Cost Category', description: 'Zmiany programu względem słownika globalnego.', group: 'dictionaries', actions: [], lastChange: null,
    columns: global[1]!.columns,
    rows: [r(['400100', 'LABOR', 'Wynagrodzenia'], true), r(['400200', 'MATERIAL', 'Materiały bezpośrednie'], true), r(['490010', 'ODC', 'Licencje programu'])],
  },
  {
    code: 'project-settings', name: 'Parametry programu', description: 'Parametry programu: Pole kwoty ACTUALS, Przebieg.', group: 'configuration', actions: [], lastChange: '2026-11-02 08:00 · e101002',
    columns: [c('Parametr', { key: true, required: true, type: 'choice', choices: ['Pole kwoty ACTUALS', 'Przebieg'] }), c('Wartość', { required: true, lookup: 'project-settings', lookupBy: 'Parametr' }), c('Opis')],
    // MRO-2026 – nowy program bez parametrów (przebieg odrzucony w etapie Weryfikacja programu).
    rows: code === 'MRO-2026' ? [] : [r(['Pole kwoty ACTUALS', 'ValueObjCrcy', null])],
  },
  {
    code: 'project-sources', name: 'Źródła danych', description: 'Definicje źródeł (Administracja) importowane dla programu.', group: 'configuration', actions: ['source'], lastChange: null,
    columns: [c('Definicja źródła', { key: true, lookup: 'project-sources' }), c('Opis')],
    rows: code === 'MRO-2026' ? [] : [r(['ACTUALS', null])],
  },
];

const projects = new Map<string, Dict[]>();
const scope = (p?: string | null): Dict[] => {
  if (!p) return global;
  if (!projects.has(p)) projects.set(p, project(p));
  return projects.get(p)!;
};
const find = (dictionary: string, p?: string | null) => {
  const d = scope(p).find((x) => x.code === dictionary);
  if (!d) throw new MockError('InvalidParams', `Nie ma słownika ${dictionary}.`);
  return d;
};

const resolve = (column: DictionaryColumn, text: string | null): string | null => {
  const t = text?.trim() ?? '';
  if (!t) return null;
  const options = column.lookup ? lookups[column.lookup] ?? [] : null;
  const hit = options?.find((o) => o.value.toLowerCase() === t.toLowerCase() || o.label.toLowerCase() === t.toLowerCase());
  return hit?.value ?? t;
};

const check = (column: DictionaryColumn, value: string | null): CellResult => {
  const fail = (level: 'error' | 'warning', message: string): CellResult => ({ value, level, message });
  if (value === null) return column.required ? fail('error', `${column.name}: wartość wymagana`) : { value, level: null, message: null };
  if ((column.type === 'decimal' || column.type === 'integer') && Number.isNaN(Number(value.replace(/\s/g, '').replace(',', '.'))))
    return fail('error', `${column.name}: oczekiwana liczba, np. 1 234,5`);
  if (column.type === 'date' && !/^\d{4}-\d{2}-\d{2}$/.test(value)) return fail('error', `${column.name}: data w formacie RRRR-MM-DD`);
  if (column.type === 'choice' && !column.choices?.includes(value)) return fail('error', `${column.name}: dozwolone ${column.choices?.join(', ')}`);
  if (column.lookup && !(lookups[column.lookup] ?? []).some((o) => o.value === value)) return fail('warning', `${column.name}: „${value}” nie ma w słowniku`);
  return { value, level: null, message: null };
};

const view = (d: Dict, p?: string | null): DictionaryTable => ({
  code: d.code, project: p ?? null, name: d.name, description: d.description, columns: d.columns,
  rows: d.rows.map((row) => ({
    ...row,
    problems: row.cells.flatMap((v, i) => {
      const res = check(d.columns[i]!, v);
      return res.level ? [{ column: i, level: res.level, message: res.message! }] : [];
    }),
  })),
  lookups: Object.fromEntries([
    ...d.columns.flatMap((x) => (x.lookup ? [[x.lookup, lookups[x.lookup] ?? []] as const] : [])),
    ...d.columns.flatMap((x) => (x.lookup && x.lookupBy ? Object.keys(lookups).filter((k) => k.startsWith(`${x.lookup}|`)).map((k) => [k, lookups[k] ?? []] as const) : [])),
  ]),
  readAt: new Date().toISOString(),
});

const stamp = () => `${new Date().toISOString().slice(0, 16).replace('T', ' ')} · e100231`;
const history = new Map<number, HistoryItem[]>();
const pendingFiles = new Map<string, { dictionary: string; project: string | null; rows: DictionaryRow[] }>();

function save(d: Dict, rows: RowInput[], removed: RowInput[], confirm: boolean, p?: string | null): SaveResult {
  const issues = rows.flatMap((row, i) =>
    row.cells.flatMap((v, ci) => {
      const res = check(d.columns[ci]!, v);
      return res.level ? [{ level: res.level, message: `Wiersz ${i + 1}: ${res.message}`, element: `wiersz ${i + 1}`, row: i }] : [];
    }),
  );
  const keys = rows.map((row) => d.columns.filter((x) => x.key).map((_, ci) => (row.cells[ci] ?? '').toLowerCase()).join('|'));
  keys.forEach((k, i) => keys.indexOf(k) !== i && issues.push({ level: 'error', message: `Wiersz ${i + 1}: klucz powtarza się`, element: `wiersz ${i + 1}`, row: i }));
  if (issues.some((x) => x.level === 'error')) return { status: 'rejected', message: 'Słownik nie został zapisany – popraw błędy.', issues, table: null };
  if (issues.length && !confirm) return { status: 'needsConfirmation', message: 'Są ostrzeżenia – zapisz mimo nich albo popraw.', issues, table: null };
  const inherited = d.rows.filter((x) => x.inherited);
  const next = rows.map<DictionaryRow>((row) => {
    const old = d.rows.find((x) => x.rowId !== null && x.rowId === row.rowId);
    if (old && old.cells.every((v, i) => v === row.cells[i])) return old;
    const id = old?.rowId ?? nextId++;
    history.set(id, [{ when: stamp(), who: 'e100231 (Ty)', values: row.cells.filter(Boolean).join(' · '), note: 'bieżąca' }, ...(history.get(id) ?? []).map((h) => ({ ...h, note: 'zastąpiona' }))]);
    return { rowId: id, version: (old?.version ?? 0) + 1, cells: row.cells, inherited: false, problems: [] };
  });
  d.rows = [...inherited.filter((x) => !rows.some((row) => row.cells[0] === x.cells[0])), ...next];
  void removed;
  d.lastChange = stamp();
  return { status: 'saved', message: `Zapisano słownik „${d.name}”.`, issues, table: view(d, p) };
}

function preview(d: Dict, p: string | null, rows: DictionaryRow[], source: string): DictionaryPreview {
  const token = `t${nextId++}`;
  pendingFiles.set(token, { dictionary: d.code, project: p, rows });
  const added = rows.filter((x) => !d.rows.some((o) => o.cells[0] === x.cells[0]));
  return {
    read: true, message: `Wczytano ${rows.length} wierszy.`, token, source, added: added.length, changed: 1, removed: 0,
    lines: [...added.map((x) => `+ ${x.cells.filter(Boolean).join(' · ')}`), `~ ${rows[0]?.cells.filter(Boolean).join(' · ')}`],
    issues: [], issueCount: 0, hasErrors: false, hasChanges: true,
  };
}

// Formuły narzutów CAS – pule, grupy, formuły (klocki); problem – prosta kontrola zapętlenia i budowy (naprawdę: C# CasFormula).
const casPools = [{ id: 1, name: 'Fringe', isFccom: false }, { id: 2, name: 'Overhead', isFccom: false }, { id: 3, name: 'G&A', isFccom: false }, { id: 4, name: 'FCCOM', isFccom: true }];
const casGroups = [
  { id: 10, name: 'ENG', description: 'Inżynieria', formulas: new Map<number, string[]>([[1, ['base', '*', 'r:1']], [2, ['(', 'base', '+', 'p:1', ')', '*', 'r:2']]]) },
  { id: 11, name: 'MFG', description: 'Produkcja', formulas: new Map<number, string[]>([[1, ['base', '*', 'r:1']], [3, ['base', '*', 'r:3']]]) },
];
const casName = (id: number) => casPools.find((p) => p.id === id)?.name ?? '(kategoria usunięta)';
const casReadable = (tokens: string[]) =>
  tokens.map((t) => (t === 'base' ? 'Base cost elements' : t.startsWith('p:') ? casName(Number(t.slice(2))) : t.startsWith('r:') ? `wskaźnik ${casName(Number(t.slice(2)))}` : ({ '*': '×', '/': '÷', '-': '−' } as Record<string, string>)[t] ?? t)).join(' ');
const casProblem = (pool: number, tokens: string[], all: Map<number, string[]>): string | null => {
  if (tokens.length === 0) return 'Formuła jest pusta – dodaj klocki.';
  if (tokens.includes(`p:${pool}`)) return 'Narzut kategorii nie może zależeć od niego samego – usuń klocek narzutu tej kategorii (wskaźnik kategorii jest dozwolony).';
  const refs = tokens.filter((t) => t.startsWith('p:')).map((t) => Number(t.slice(2)));
  if (refs.some((r) => all.get(r)?.includes(`p:${pool}`))) return 'narzut zależy od samego siebie (zapętlenie formuł)';
  let expect = true;
  let depth = 0;
  for (const t of tokens) {
    if (t === '(') depth++;
    else if (t === ')') depth--;
    else if ('+-*/'.includes(t)) { if (expect) return 'Dwa operatory obok siebie albo operator na początku.'; expect = true; }
    else { if (!expect) return 'Brak operatora między klockami – wstaw +, −, × albo ÷.'; expect = false; }
  }
  if (expect) return 'Formuła nie może kończyć się operatorem.';
  return depth !== 0 ? 'Niedomknięte nawiasy.' : null;
};
const casCells = (formulas: Map<number, string[]>) =>
  casPools.filter((p) => formulas.has(p.id)).map((p) => ({ pool: p.id, tokens: formulas.get(p.id)!, readable: casReadable(formulas.get(p.id)!), problem: casProblem(p.id, formulas.get(p.id)!, formulas) }));
const casView = (message: string) => ({ pools: casPools, groups: casGroups.map((g) => ({ id: g.id, name: g.name, description: g.description, cells: casCells(g.formulas) })), message });

let pendingOpen: { dictionary: string; filter: string | null } | null = null;
const hr = [
  { usrid: 'e103001', name: 'Marek Wójcik', details: '30011 · e103001 · marek.wojcik@pzl.example · ENG' },
  { usrid: 'e103002', name: 'Magdalena Kamińska', details: '30012 · e103002 · magdalena.kaminska@pzl.example · MFG' },
  { usrid: 'e100231', name: 'Anna Nowak', details: '10023 · e100231 · anna.nowak@pzl.example · ENG' },
];

/** Braki parametrów programu do etapu Weryfikacja programu atrapy przebiegu (C#: RunService.VerifyStep). */
export function programParamsMissing(code: string): Array<{ element: string; message: string }> {
  const sources = find('project-sources', code).rows.map((x) => x.cells[0]).filter((v): v is string => !!v);
  const amount = find('project-settings', code).rows.find((x) => x.cells[0] === 'Pole kwoty ACTUALS')?.cells[1] ?? null;
  const active = sourceOptions().map((o) => o.value.toLowerCase());
  return [
    ...(sources.length === 0 ? [{ element: 'Źródła danych', message: 'Program nie ma źródeł danych – dodaj definicje źródeł w słowniku „Źródła danych”.' }] : []),
    ...sources.filter((x) => !active.includes(x.toLowerCase())).map((x) => ({ element: 'Źródła danych', message: `Źródło ${x}: brak aktywnej definicji z prefiksem plików.` })),
    ...(!amount || !currencySets.some((x) => x.value === amount)
      ? [{ element: 'Waluta ACTUALS', message: `Zestaw walutowy ACTUALS ${amount ? `nieznany (${amount})` : 'nieustawiony'} – „Parametry programu” → Pole kwoty ACTUALS.` }]
      : []),
  ];
}

export const dictionariesMocks: Record<string, MockHandler> = {
  'Dictionaries.List': (params) => {
    const p = (params as { project?: string | null } | null)?.project;
    return scope(p).map<DictionaryListItem>((d) => ({ code: d.code, name: d.name, description: d.description, rows: d.rows.length, lastChange: d.lastChange, group: d.group, actions: d.actions }));
  },
  'Dictionaries.Get': (params) => {
    const { dictionary, project: p } = params as { dictionary: string; project?: string | null };
    return view(find(dictionary, p), p);
  },
  'Dictionaries.TakeOpen': () => {
    const open = pendingOpen;
    pendingOpen = null;
    return open;
  },
  'Dictionaries.CheckCells': (params) => {
    const { dictionary, project: p, cells } = params as { dictionary: string; project?: string | null; cells: Array<{ column: number; text: string | null }> };
    const d = find(dictionary, p);
    return cells.map((x) => {
      const column = d.columns[x.column];
      if (!column) throw new MockError('InvalidParams', `Kolumna ${x.column} spoza słownika`);
      return check(column, resolve(column, x.text));
    });
  },
  'Dictionaries.Save': (params) => {
    const { dictionary, project: p, rows, removed, confirmWarnings } = params as { dictionary: string; project?: string | null; rows: RowInput[]; removed: RowInput[]; confirmWarnings: boolean };
    return save(find(dictionary, p), rows, removed, confirmWarnings, p);
  },
  'Dictionaries.History': (params) => {
    const { rowId } = params as { rowId: number };
    return history.get(rowId) ?? [{ when: '2026-11-02 08:00', who: 'e101002', values: '(wersja z migracji)', note: 'bieżąca' }];
  },
  'Dictionaries.Export': (params) => {
    const { dictionary, project: p } = params as { dictionary: string; project?: string | null };
    const file = p ? `${p}_slowniki_programu.xlsx` : `${find(dictionary).name}.xlsx`;
    return { done: true, message: `Zapisano plik C:\\Users\\demo\\Documents\\${file}.`, path: `C:\\Users\\demo\\Documents\\${file}` };
  },
  'Dictionaries.ReadFile': (params) => {
    const { dictionary, project: p } = params as { dictionary: string; project?: string | null };
    const d = find(dictionary, p);
    const extra = { rowId: null, version: null, cells: d.columns.map((x, i) => (i === 0 ? 'NOWY-1' : x.choices?.[0] ?? null)), inherited: false, problems: [] };
    return preview(d, p ?? null, [...d.rows.filter((x) => !x.inherited), extra], 'slownik.xlsx');
  },
  'Dictionaries.ApplyFile': (params) => {
    const { token } = params as { token: string };
    const file = pendingFiles.get(token);
    if (!file) throw new MockError('Stale', 'Podgląd wygasł – wczytaj plik ponownie.');
    pendingFiles.delete(token);
    const d = find(file.dictionary, file.project);
    return save(d, file.rows.map((x) => ({ rowId: x.rowId, version: x.version, cells: x.cells })), [], true, file.project);
  },
  'Dictionaries.DiscardFile': (params) => pendingFiles.delete((params as { token: string }).token),
  'Dictionaries.SearchPersons': (params) => {
    const text = (params as { text: string }).text.toLowerCase();
    const known = new Set(global[0]!.rows.map((x) => x.cells[0]));
    return { available: true, message: null, persons: hr.filter((x) => `${x.name} ${x.details}`.toLowerCase().includes(text)).map((x) => ({ ...x, blocked: known.has(x.usrid) ? 'już w słowniku' : null })) };
  },
  'Dictionaries.AddPersons': (params) => {
    const { usrids } = params as { usrids: string[] };
    const d = global[0]!;
    const added = hr.filter((x) => usrids.includes(x.usrid)).map((x) => r([x.usrid, x.name, x.details.split(' · ')[2] ?? null, x.details.split(' · ')[3] ?? null, 'tak']));
    return preview(d, null, [...d.rows, ...added], 'HR (PZLHRPROD)');
  },
  'Dictionaries.FillFromActuals': () => {
    const d = global[1]!;
    return preview(d, null, [...d.rows, r(['400555', 'ODC', 'Element z ACTUALS'])], 'ACTUALS');
  },
  'CasFormulas.Get': () => casView(''),
  'CasFormulas.Check': (params) => casCells(new Map((params as { formulas: Array<{ pool: number; tokens: string[] | null }> }).formulas.filter((f) => f.tokens).map((f) => [f.pool, f.tokens!]))),
  'CasFormulas.Save': (params) => {
    const { changes } = params as { changes: Array<{ group: number; pool: number; tokens: string[] | null }> };
    for (const c of changes) {
      const g = casGroups.find((x) => x.id === c.group)!;
      if (c.tokens) g.formulas.set(c.pool, c.tokens);
      else g.formulas.delete(c.pool);
    }
    return { status: 'saved', message: `Zapisano zmiany formuł: ${changes.length}.`, formulas: casView(`Zapisano zmiany formuł: ${changes.length}.`) };
  },
  'P1s.Get': () => ({
    available: true,
    message: '7 elementów LOG.WBS',
    tree: [
      { title: 'Internal Work', greyed: false, children: [{ title: 'Development', greyed: false, children: [{ title: 'Rozwój', greyed: false, children: [
        { title: 'AC-I39 – Projekt AC-I39', greyed: false, children: [{ title: 'AC-I39.1 – Pakiet 1', greyed: false, children: [
          { title: 'AC-I39.1.01 – Zlecenie 01', greyed: false, children: [{ title: 'AC-I39.1.01.01 – ENG', greyed: false, children: [] }, { title: 'AC-I39.1.01.02 – MFG', greyed: true, children: [] }] },
        ] }] },
      ] }] }] },
      { title: 'Bez kategorii w WBS', greyed: false, children: [{ title: 'MC-00 – Projekt MC-00', greyed: false, children: [{ title: 'MC-00.001 – Grupa 001', greyed: true, children: [] }] }] },
    ],
  }),
  'P1s.Search': (params) => {
    const t = (params as { text: string }).text.toLowerCase();
    return ['AC-I39 – Projekt AC-I39', 'AC-I39.1 – Pakiet 1', 'AC-I39.1.01 – Zlecenie 01', 'MC-00 – Projekt MC-00'].filter((x) => x.toLowerCase().includes(t));
  },
};

/** Atrapa „Popraw w aplikacji” (podgląd powłoki): słownik z filtrem do otwarcia. */
export const mockOpenDictionary = (dictionary: string, filter: string | null) => {
  pendingOpen = { dictionary, filter };
};
