import type { AdminView, ConfigSaveResult, DefinitionInput, LocationInput, Parser, ParserFieldInput, ParserInput, SourceDefinition, SourceLocation } from '../contracts/administration';
import { type MockHandler } from './mockTransport';

// Atrapa Administracji – definicje źródeł, parsery i lokalizacje z historią wersji (walidacja jak SourceConfigService, w skrócie).
const at = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();
const user = 'PZL\\anowak';
const base = (id: number, version: number, active = true) => ({ id, version, active, recordedAt: at(10 - version), recordedBy: user, supersededAt: null, supersededBy: null });

const fieldTypes = [
  { value: 'text', label: 'tekst' },
  { value: 'decimal', label: 'kwota / liczba' },
  { value: 'integer', label: 'liczba całkowita' },
  { value: 'date', label: 'data' },
];

let parsers: Parser[] = [
  {
    ...base(1, 2), parserId: 1, code: 'ACTUALS', name: 'Koszty rzeczywiste (ACTUALS)', table: 'ACTUALS', slotUsage: 'T 3/40 · N 1/20 · I 0/10 · D 1/10',
    fields: [
      { field: 'WbsElement', column: 'WBS Element', type: 'text', length: 100, padDigits: null, required: true, slot: 'T01' },
      { field: 'CostElement', column: 'Cost Element', type: 'text', length: 20, padDigits: 10, required: true, slot: 'T02' },
      { field: 'Amount', column: 'Val.in rep.cur.', type: 'decimal', length: null, padDigits: null, required: true, slot: 'N01' },
      { field: 'PostingDate', column: 'Posting Date', type: 'date', length: null, padDigits: null, required: false, slot: 'D01' },
      { field: 'Name', column: 'Name', type: 'text', length: 400, padDigits: null, required: false, slot: 'T03' },
    ],
  },
  { ...base(2, 1), parserId: 2, code: 'CES', name: 'Koszty CES', table: 'CES', slotUsage: 'T 1/40 · N 1/20 · I 0/10 · D 0/10', fields: [
    { field: 'Wbs', column: 'WBS', type: 'text', length: 100, padDigits: null, required: true, slot: 'T01' },
    { field: 'Value', column: 'Value', type: 'decimal', length: null, padDigits: null, required: false, slot: 'N01' },
  ] },
];
let definitions: SourceDefinition[] = [
  { ...base(1, 3), definitionId: 1, code: 'ACTUALS', prefix: 'ACTUALS_', reportType: 'Koszty rzeczywiste SAP', parser: 'ACTUALS', isCurrent: true },
  { ...base(2, 1), definitionId: 2, code: 'CES', prefix: 'CES_COSTS_', reportType: 'Koszty CES', parser: 'CES', isCurrent: true },
  { ...base(3, 1, false), definitionId: 3, code: 'FORECAST', prefix: 'FCST_', reportType: 'Prognoza', parser: '', isCurrent: true },
];
let locations: SourceLocation[] = [
  { ...base(1, 2), locationId: 1, name: 'RABIT', path: '\\\\lmsp4-intl.external.lmco.com@SSL\\DavWWWRoot\\sites\\RabbitReporting\\Shared Documents\\E456659', isCurrent: true },
  { ...base(2, 1, false), locationId: 2, name: 'Koszty CES', path: '\\\\fs01\\EV\\RABIT\\CES', isCurrent: true },
];
const history = new Map<string, unknown[]>();
let nextId = 100;

const fail = (message: string, issues: string[]): ConfigSaveResult => ({ success: false, message, issues: issues.map((m) => ({ level: 'error', message: m, element: null })) });
const ok = (message: string): ConfigSaveResult => ({ success: true, issues: [], message });
const stamp = <T extends { id: number; version: number; recordedAt: string; recordedBy: string; supersededAt: string | null }>(old: T | undefined, key: string, row: T): T => {
  if (old) history.set(key, [{ ...old, supersededAt: new Date().toISOString(), supersededBy: user, isCurrent: false }, ...(history.get(key) ?? [])]);
  return { ...row, id: nextId++, version: (old?.version ?? 0) + 1, recordedAt: new Date().toISOString(), recordedBy: user, supersededAt: null };
};
const number = (text: string) => (text.trim() === '' ? null : /^\d+$/.test(text.trim()) ? Number(text) : -1);

/** Aktywne definicje źródeł – lista „Definicja źródła” słownika programu „Źródła danych” (ProjectService.SourceOptions). */
export const sourceOptions = () => definitions.filter((d) => d.active).map((d) => ({ value: d.code, label: `${d.code} (${d.prefix})` }));

export const administrationMocks: Record<string, MockHandler> = {
  'Admin.Get': (): AdminView => ({ definitions, locations, parsers, fieldTypes, defaultTextLength: 400 }),
  'Admin.DefinitionHistory': (p) => {
    const { id } = p as { id: number };
    return [...definitions.filter((d) => d.definitionId === id), ...(history.get(`d${id}`) ?? [])];
  },
  'Admin.ParserHistory': (p) => {
    const { id } = p as { id: number };
    return [...parsers.filter((x) => x.parserId === id), ...(history.get(`p${id}`) ?? [])];
  },
  'Admin.SaveDefinition': (p) => {
    const r = p as DefinitionInput;
    const issues: string[] = [];
    if (!r.code.trim()) issues.push('Kod źródła: pole wymagane');
    if (!r.prefix.trim()) issues.push('Prefiks pliku: pole wymagane');
    if (definitions.some((d) => d.definitionId !== r.definitionId && d.prefix.toUpperCase() === r.prefix.trim().toUpperCase()))
      issues.push(`Prefiks ${r.prefix} jest już używany`);
    if (issues.length) return fail('Definicja ma błędy – nie zapisano.', issues);
    const old = definitions.find((d) => d.definitionId === r.definitionId);
    if (old && old.version !== r.version) return fail('Definicję zmieniono w międzyczasie – odśwież i popraw ponownie.', []);
    const row = stamp(old, `d${r.definitionId}`, { ...(old ?? base(0, 0)), definitionId: r.definitionId ?? nextId++, code: r.code.trim().toUpperCase(), prefix: r.prefix.trim(), reportType: r.reportType, parser: r.parser, active: r.active, isCurrent: true });
    definitions = old ? definitions.map((d) => (d === old ? row : d)) : [...definitions, row];
    return ok(`Zapisano definicję ${row.code} (wersja ${row.version}).`);
  },
  'Admin.DeleteDefinition': (p) => {
    const r = p as { definitionId: number; version: number };
    const old = definitions.find((d) => d.definitionId === r.definitionId);
    if (!old || old.version !== r.version) return fail('Definicję zmieniono w międzyczasie – odśwież.', []);
    definitions = definitions.filter((d) => d !== old);
    return ok(`Usunięto definicję ${old.code}.`);
  },
  'Admin.DeleteParser': (p) => {
    const r = p as { id: number; version: number };
    const old = parsers.find((x) => x.parserId === r.id);
    if (!old || old.version !== r.version) return fail('Parser zmieniono albo usunięto w międzyczasie – odśwież dane.', []);
    if (old.code === 'ACTUALS') return fail(`Parsera ${old.code} nie można usunąć – korzystają z niego raporty i procedury w bazie. Można go wyłączyć (Aktywny).`, []);
    const used = definitions.filter((d) => d.parser === old.code).map((d) => d.code);
    if (used.length) return fail(`Parser ${old.code} jest wskazany w definicjach: ${used.join(', ')} – zmień parser tych definicji albo je usuń.`, []);
    parsers = parsers.filter((x) => x !== old);
    return ok(`Usunięto parser ${old.code}.`);
  },
  'Admin.DeleteLocation': (p) => {
    const r = p as { id: number; version: number };
    const old = locations.find((l) => l.locationId === r.id);
    if (!old || old.version !== r.version) return fail('Lokalizację zmieniono albo usunięto w międzyczasie – odśwież dane.', []);
    locations = locations.filter((l) => l !== old);
    return ok(`Usunięto lokalizację ${old.name}.`);
  },
  'Admin.SaveLocation': (p) => {
    const r = p as LocationInput;
    const issues = [...(r.name.trim() ? [] : ['Nazwa: pole wymagane']), ...(r.path.trim() ? [] : ['Ścieżka: pole wymagane'])];
    if (issues.length) return fail('Lokalizacja ma błędy – nie zapisano.', issues);
    const old = locations.find((l) => l.locationId === r.locationId);
    const path = r.path.startsWith('https://')
      ? r.path.replace(/^https:\/\/([^/]+)\//, '\\\\$1@SSL\\DavWWWRoot\\').replaceAll('/', '\\').replaceAll('%20', ' ')
      : r.path.trim();
    const row = stamp(old, `l${r.locationId}`, { ...(old ?? base(0, 0)), locationId: r.locationId ?? nextId++, name: r.name.trim(), path, active: r.active, isCurrent: true });
    locations = old ? locations.map((l) => (l === old ? row : l)) : [...locations, row];
    return ok(`Zapisano lokalizację ${row.name}.`);
  },
  'Admin.SaveParser': (p) => {
    const r = p as ParserInput;
    const issues: string[] = [];
    if (!/^[A-Z][A-Z0-9_]*$/.test(r.code.trim().toUpperCase())) issues.push('Kod parsera: wielkie litery, cyfry i _');
    if (!r.name.trim()) issues.push('Nazwa: pole wymagane');
    r.fields.forEach((f, i) => {
      if (!/^[A-Za-z][A-Za-z0-9_]*$/.test(f.field)) issues.push(`Pole ${i + 1}: nazwa pola – litera, potem litery, cyfry i _`);
      if (number(f.length) === -1) issues.push(`Pole ${f.field}: długość musi być liczbą`);
    });
    if (issues.length) return fail('Parser ma błędy – nie zapisano.', issues);
    const old = parsers.find((x) => x.parserId === r.parserId);
    let slot = 10;
    const fields = r.fields.map((f) => ({ field: f.field, column: f.column, type: f.type, length: number(f.length), padDigits: number(f.padDigits), required: f.required, slot: f.slot || `${f.type[0]!.toUpperCase()}${slot++}` }));
    const row = stamp(old, `p${r.parserId}`, { ...(old ?? base(0, 0)), parserId: r.parserId ?? nextId++, code: old?.code ?? r.code.trim().toUpperCase(), name: r.name.trim(), table: old?.table ?? r.code, fields, active: r.active, slotUsage: `T ${fields.filter((f) => f.type === 'text').length}/40 · N ${fields.filter((f) => f.type === 'decimal').length}/20` });
    parsers = old ? parsers.map((x) => (x === old ? row : x)) : [...parsers, row];
    return ok(`Zapisano parser ${row.code} (wersja ${row.version}).`);
  },
  'Admin.ColumnsFromFile': (p) => {
    const { fields } = p as { fields: ParserFieldInput[] };
    const file = { 'WBS Element': 'M28-01-002', 'Cost Element': '4100001', 'Val.in rep.cur.': '1 250,00', 'Posting Date': '2026-11-14', 'Invoice Number': 'FV/2026/114', Partner: 'ACME' } as Record<string, string>;
    const known = new Set(fields.map((f) => f.column.trim().toLowerCase()));
    const added = Object.keys(file).filter((c) => !known.has(c.toLowerCase()));
    const missing = fields.filter((f) => f.column.trim() && !(f.column.trim() in file)).map((f) => f.column);
    const all = [...fields, ...added.map((c) => ({ field: c.replace(/[^A-Za-z0-9]/g, ''), column: c, type: 'text', length: '400', padDigits: '', required: false, slot: '' }))];
    return {
      done: true,
      message: `Plik ACTUALS_M28_2026-11.xlsx (arkusz Dane): ${Object.keys(file).length} kolumn. ` +
        (added.length ? `Nowe pola (${added.length}): ${added.join(', ')} – sprawdź typy. ` : 'Nowych kolumn brak. ') +
        (missing.length ? `Kolumn parsera nie ma w pliku: ${missing.join(', ')} – wyczyść „Kolumna w pliku” albo usuń pole. ` : '') + 'Zapisz parser.',
      fields: all.map((f) => ({ ...f, sample: !f.column.trim() ? '' : (file[f.column.trim()] ?? '— brak kolumny w pliku —') })),
    };
  },
};
