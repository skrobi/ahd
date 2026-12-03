import type { RunActionNames, RunRuleInput, RunRuleView, RunSaveResult, RunStepView, RunTemplateInput, RunTemplateView, RunTemplatesView } from '../contracts/runTemplates';
import { type MockHandler } from './mockTransport';

// Atrapa ekranu Przebiegi – szablony i reguły walidacji (walidacja jak RunTemplateService / RunTemplatesApi, w skrócie).
const a: RunActionNames = {
  import: 'Import źródeł', pin: 'Przypięcie stanu', checks: 'Kontrole', approval: 'Zatwierdzenie', approveActuals: 'Zatwierdzenie ACTUALS',
  approveEtc: 'Zatwierdzenie ETC', reconcile: 'Łączenie źródeł', closePeriod: 'Zamknięcie okresu', startEtc: 'Uruchomienie ETC',
};
const step = (name: string, action: string, extra: Partial<RunStepView> = {}): RunStepView => ({
  name, action, warningGate: 'Potwierdzenie', approval: false, description: '', condition: 'Każdy przebieg', notify: false, rules: [], fixed: false, ...extra,
});
const VERIFY = 'Weryfikacja programu';
const fixed = [
  step(VERIFY, VERIFY, { warningGate: 'Informacja', fixed: true,
    description: 'Czy program ma parametry wymagane do przebiegu: źródła danych (prefiksy plików), zestaw walutowy ACTUALS, lokalizacja RABIT; błąd – przebieg odrzucony.' }),
  step('Import źródeł', a.import, { warningGate: 'Informacja', fixed: true,
    description: 'Import plików ze słownika programu „Źródła danych” – tylko kompletny zestaw: błąd któregokolwiek pliku wycofuje wszystkie pliki importu i odrzuca przebieg.' }),
  step('Przypięcie stanu', a.pin, { warningGate: 'Informacja', fixed: true, description: 'Dane ACTUALS programu w chwili przebiegu; porównanie z poprzednim przebiegiem.' }),
];
const approval = step('Zatwierdzenie analityka', a.approval, { approval: true, description: 'Analityk zatwierdza wynik przebiegu (komentarz w dzienniku).' });
const actuals = step('Zatwierdzenie ACTUALS', a.approveActuals, { warningGate: 'Informacja', approval: true });

const tablesOf = (sql: string) => ['biezace', 'poprzednie', 'ev', 'ev_poprzednie', 'cost_category', 'wp_cam', 'stawki', 'harmonogram']
  .filter((t) => new RegExp(`\\b${t}\\b`, 'i').test(sql));
const check = (r: RunRuleInput) => {
  const name = r.name.trim();
  const sql = r.sql.trim();
  const error = !name ? 'Nazwa reguły pusta' : name.length > 200 ? 'Nazwa reguły – najwyżej 200 znaków'
    : !sql ? 'Zapytanie puste' : !/^\s*(select|with)\b/i.test(sql) ? 'Dozwolone tylko zapytanie SELECT (albo WITH … SELECT)'
    : /\b(insert|update|delete|drop|alter|exec|merge|truncate)\b/i.test(sql) ? 'Zapytanie zawiera niedozwolone polecenie' : '';
  return { error, tables: tablesOf(sql) };
};
const rule = (name: string, level: string, sql: string, description = '', resultTemplate = '', isActive = true): RunRuleView =>
  ({ name, level, isActive, sql, resultTemplate, description, ...check({ name, level, isActive, sql, resultTemplate, description }) });

let rules: RunRuleView[] = [
  rule('Mniej wierszy niż w poprzednim przebiegu', 'ERROR', 'SELECT COUNT(*) AS Wiersze FROM biezace HAVING COUNT(*) < (SELECT COUNT(*) FROM poprzednie)', 'Import mógł się nie udać.'),
  rule('Cost element spoza słownika Cost Category', 'ERROR', 'SELECT DISTINCT b.CostElement FROM biezace b LEFT JOIN cost_category c ON c.CostElement = b.CostElement WHERE c.CostElement IS NULL',
    'Uzupełnij słownik Cost Category.', 'Cost element {CostElement} spoza słownika'),
  rule('Ujemny koszt elementu WBS', 'WARNING', 'SELECT ElementWBS, SUM(Kwota) AS Saldo\nFROM biezace\nGROUP BY ElementWBS\nHAVING SUM(Kwota) < -1', '', '{ElementWBS}: saldo {Saldo}'),
  rule('WP bez budżetu', 'WARNING', 'SELECT w.WP FROM wp_cam w LEFT JOIN harmonogram h ON h.WP = w.WP WHERE h.WP IS NULL'),
  rule('Największe odchylenia raport do raportu', 'INFO', 'SELECT TOP 10 ElementWBS, SUM(Kwota) AS Kwota FROM biezace GROUP BY ElementWBS', '', '', false),
  rule('Stara reguła', 'WARNING', 'UPDATE biezace SET Kwota = 0'),
];
let rulesAreStarters = true;
let nextId = 10;
let templates: RunTemplateView[] = [
  { id: 1, code: 'Wewnętrzny', projectType: 'Wszystkie', isActive: true, description: 'Przebieg programów wewnętrznych i SAC.', programs: ['E456659', 'SAC-12'], steps: [
    ...fixed,
    step('Spójność ACTUALS', a.checks, { rules: ['Mniej wierszy niż w poprzednim przebiegu', 'Cost element spoza słownika Cost Category', 'Ujemny koszt elementu WBS'] }),
    actuals,
    step('Struktura i słowniki', a.checks, { warningGate: 'Informacja', rules: ['WP bez budżetu', 'Reguła usunięta'] }),
    step('Uruchomienie ETC', a.startEtc, { warningGate: 'Potwierdzenie', condition: 'Przebieg zamykający', notify: true }),
    step('Zatwierdzenie ETC', a.approveEtc, { warningGate: 'Informacja', approval: true, condition: 'Przebieg zamykający', notify: false }),
    approval,
    step('Zamknięcie okresu', a.closePeriod, { warningGate: 'Informacja', approval: true, condition: 'Przebieg zamykający' }),
  ] },
  { id: 2, code: 'Szybki', projectType: 'SAC', isActive: false, description: '', programs: [], steps: [...fixed, step('Walidacja', a.checks), approval] },
];

const ok = (message: string, warnings: string[] = []): RunSaveResult => ({ success: true, message, issues: warnings.map((m) => ({ level: 'warning', message: m, element: null })) });
const fail = (message: string, issues: { message: string; element?: string }[] = []): RunSaveResult =>
  ({ success: false, message, issues: issues.map((i) => ({ level: 'error', message: i.message, element: i.element ?? null })) });
const same = (x: string, y: string) => x.trim().toLowerCase() === y.trim().toLowerCase();

export const runTemplatesMocks: Record<string, MockHandler> = {
  'RunTemplates.Get': (): RunTemplatesView => ({
    templates, rules, rulesAreStarters,
    missingStarters: !templates.some((t) => same(t.code, 'CAS')),
    projects: [{ code: 'E456659', name: 'Program E456659', projectType: 'WEWNETRZNY' }, { code: 'CAS-01', name: 'Program CAS', projectType: 'CAS' }],
    projectTypes: ['Wszystkie', 'WEWNETRZNY', 'SAC', 'CAS'],
    levels: ['ERROR', 'WARNING', 'INFO'],
    gates: ['Potwierdzenie', 'Informacja'],
    conditions: ['Każdy przebieg', 'Przebieg zamykający'],
    ruleTables: [
      { name: 'biezace', description: 'ACTUALS przypięte w uruchomieniu – cała pula', columns: ['ElementWBS', 'CostElement', 'Rok', 'Okres', 'RokOkres', 'Kwota'] },
      { name: 'poprzednie', description: 'To samo z poprzedniego przebiegu', columns: ['jak biezace'] },
      { name: 'cost_category', description: 'Cost Category programu', columns: ['CostElement', 'Opis', 'CostCategory'] },
      { name: 'wp_cam', description: 'WP i CAM programu', columns: ['ElementP1S', 'WP', 'CAM', 'MPK'] },
      { name: 'harmonogram', description: 'Harmonogram i budżet programu', columns: ['WP', 'BAC', 'Waluta'] },
      { name: '@BiezacyOkres', description: 'Bieżący okres kalendarza okresów, tekst „RRRR/OO”', columns: [] },
      { name: 'kolumny wyniku', description: 'Opcjonalne kolumny o znaczeniu w zakładce Przebieg programu', columns: ['Problem', 'Wskazowka', 'Slownik', 'Filtr'] },
    ],
    palette: [
      { key: 'checks', label: 'Etap walidacji', hint: 'Etap z zaznaczonymi regułami walidacji', step: step('Walidacja', a.checks), unique: false },
      { key: 'approval', label: 'Zatwierdzenie', hint: 'Etap, na którym przebieg czeka na zatwierdzenie analityka', step: { ...approval, name: 'Zatwierdzenie' }, unique: false },
      { key: 'actuals', label: 'Zatwierdzenie ACTUALS', hint: 'Klocek systemowy (najwyżej jeden)', step: actuals, unique: true },
      { key: 'start-etc', label: 'Uruchomienie ETC', hint: 'Klocek systemowy (najwyżej jeden, przed Zatwierdzeniem ETC)', step: step('Uruchomienie ETC', a.startEtc, { warningGate: 'Potwierdzenie', condition: 'Przebieg zamykający', notify: true }), unique: true },
      { key: 'etc', label: 'Zatwierdzenie ETC', hint: 'Klocek systemowy (najwyżej jeden)', step: step('Zatwierdzenie ETC', a.approveEtc, { warningGate: 'Informacja', approval: true, notify: true }), unique: true },
      { key: 'reconcile', label: 'Łączenie źródeł', hint: 'Klocek systemowy (najwyżej jeden)', step: step('Łączenie źródeł', a.reconcile), unique: true },
      { key: 'close', label: 'Zamknięcie okresu', hint: 'Klocek systemowy (najwyżej jeden, ostatni etap)', step: step('Zamknięcie okresu', a.closePeriod, { warningGate: 'Informacja', approval: true, condition: 'Przebieg zamykający' }), unique: true },
    ],
    newTemplateSteps: [...fixed, step('Spójność ACTUALS', a.checks), actuals, approval],
    newRuleSql: 'SELECT ElementWBS, SUM(Kwota) AS Saldo\nFROM biezace\nGROUP BY ElementWBS\nHAVING SUM(Kwota) < -1\nORDER BY SUM(Kwota)',
    actions: a,
  }),
  'RunTemplates.Save': (p) => {
    const { template: t, isNew } = p as { template: RunTemplateInput; isNew: boolean };
    const code = t.code.trim();
    if (!code) return fail('Szablon ma błędy – nie zapisano.', [{ message: 'Szablon bez nazwy' }]);
    const old = isNew ? undefined : templates.find((x) => x.id === t.id);
    if (templates.some((x) => x !== old && same(x.code, code))) return fail(`Szablon „${code}” już jest – zmień nazwę.`);
    const issues: { message: string; element?: string }[] = [];
    t.steps.forEach((s) => {
      if (!s.name.trim()) issues.push({ message: 'Etap bez nazwy', element: s.action });
      if (s.action === a.checks && s.rules.length === 0) issues.push({ message: 'Etap walidacji bez reguł', element: s.name });
    });
    if (issues.length) return fail('Szablon ma błędy – nie zapisano.', issues);
    const row: RunTemplateView = { id: old?.id ?? nextId++, code, projectType: t.projectType, isActive: t.isActive, description: t.description.trim(), programs: old?.programs ?? [],
      steps: t.steps.map((s) => ({ ...s, fixed: s.action === VERIFY || s.action === a.import || s.action === a.pin, rules: s.action === a.checks ? s.rules : [] })) };
    templates = old ? templates.map((x) => (x === old ? row : x)) : [...templates, row];
    const unknown = t.steps.flatMap((s) => s.rules).filter((r) => !rules.some((x) => same(x.name, r)));
    return ok(`Zapisano szablon „${code}”.`, unknown.map((r) => `Reguła „${r}” nie istnieje – zostanie pominięta w przebiegu`));
  },
  'RunTemplates.Delete': (p) => {
    const { code } = p as { code: string };
    const t = templates.find((x) => same(x.code, code));
    if (!t) return fail(`Szablonu „${code}” nie ma.`);
    if (t.programs.length) return fail(`Szablon „${code}” jest wybrany w programach: ${t.programs.join(', ')} – zmień przebieg tych programów.`);
    templates = templates.filter((x) => x !== t);
    return ok(`Usunięto szablon „${code}”.`);
  },
  'RunTemplates.CreateStarters': () => {
    templates = [...templates, { id: nextId++, code: 'CAS', projectType: 'CAS', isActive: true, description: 'Przebieg programów CAS (koszty po narzutach CAS).', programs: [],
      steps: [...fixed, step('Spójność ACTUALS', a.checks, { rules: ['Mniej wierszy niż w poprzednim przebiegu'] }), approval] }];
    return ok('Utworzono szablony startowe: CAS.');
  },
  'RunRules.Check': (p) => check(p as RunRuleInput),
  'RunRules.Save': (p) => {
    const { original, rule: r } = p as { original: string | null; rule: RunRuleInput };
    const c = check(r);
    if (c.error) return fail(`Reguła nie zapisana – ${c.error}.`);
    const index = original == null ? -1 : rules.findIndex((x) => same(x.name, original));
    if (rules.some((x, i) => i !== index && same(x.name, r.name))) return fail(`Reguła „${r.name.trim()}” już jest – zmień nazwę.`);
    const row = rule(r.name.trim(), r.level, r.sql.trim(), r.description.trim(), r.resultTemplate.trim(), r.isActive);
    rules = index >= 0 ? rules.map((x, i) => (i === index ? row : x)) : [...rules, row];
    rulesAreStarters = false;
    return ok(`Zapisano reguły walidacji (${rules.length}).`);
  },
  'RunRules.Delete': (p) => {
    const { name } = p as { name: string };
    const used = templates.filter((t) => t.steps.some((s) => s.rules.some((r) => same(r, name)))).map((t) => t.code);
    if (used.length) return fail(`Reguła jest zaznaczona w szablonach: ${used.join(', ')} – najpierw odznacz ją w etapach.`);
    rules = rules.filter((x) => !same(x.name, name));
    rulesAreStarters = false;
    return ok(`Zapisano reguły walidacji (${rules.length}).`);
  },
  'RunRules.Test': (p) => {
    const { rule: r, project } = p as { rule: RunRuleInput; project: string };
    const c = check(r);
    const note = `Program ${project}: uruchomienie z 2026-11-30 08:12 (poprzednie: 2026-11-23 08:05).`;
    if (c.error) return { columns: [], rows: [], descriptions: [], note, error: c.error };
    const rows = [['C.0045.01.02', '-1 250,40'], ['C.0045.03.01', '-12,00']];
    return { columns: ['ElementWBS', 'Saldo'], rows, descriptions: rows.map((x) => (r.resultTemplate ? r.resultTemplate.replace('{ElementWBS}', x[0]!).replace('{Saldo}', x[1]!) : `ElementWBS: ${x[0]}; Saldo: ${x[1]}`)), note, error: null };
  },
};
