import type { ObjectivesIssue, PoNode } from '../contracts/objectives';
import type { WizardDictionariesView, WizardDictionaryView } from '../contracts/wizard';
import { mockObjectives } from './objectivesMocks';
import type { MockHandler } from './mockTransport';

// Kreator programu w atrapie: istniejące kody M28 i S70, słowniki programu wczytywane „z pliku” (bez okna dialogowego).
const EXISTING = ['M28', 'S70', 'W3A'];
const files = new Map<string, string>();
const DICTS: Array<[string, string, boolean]> = [
  ['WpCam', 'WP i CAM', true],
  ['ScheduleBudget', 'Harmonogram i budżet', true],
  ['Milestones', 'Kamienie milowe', true],
  ['P1sMapping', 'Mapowanie P1S', false],
];

const normalize = (code: string | undefined) => (code ?? '').trim().toUpperCase().replace(/\s+/g, '');

function basics(code: string, name: string, type: string): ObjectivesIssue[] {
  const issues: ObjectivesIssue[] = [];
  if (!code) issues.push({ level: 'error', message: 'Podaj kod programu', element: 'Kod' });
  else if (!/^[A-Z0-9_-]{2,12}$/.test(code)) issues.push({ level: 'error', message: 'Kod: 2–12 znaków A–Z, 0–9, „-”, „_”', element: 'Kod' });
  else if (EXISTING.includes(code)) issues.push({ level: 'error', message: `Program ${code} już istnieje`, element: 'Kod' });
  if (!name.trim()) issues.push({ level: 'error', message: 'Podaj nazwę programu', element: 'Nazwa' });
  if (!type) issues.push({ level: 'error', message: 'Wybierz typ programu EV', element: 'Typ' });
  return issues;
}

function dictionaries(nodes: PoNode[], message: string | null = null): WizardDictionariesView {
  const elements = nodes.filter((n) => !n.isVirtual).length;
  return {
    globals: [
      { name: 'CAM (osoby)', rows: 84, lastChange: '2026-11-28 14:02' },
      { name: 'Kategorie kosztów', rows: 12, lastChange: '2026-10-03 09:15' },
      { name: 'MPK', rows: 231, lastChange: '2026-11-30 07:44' },
    ],
    dictionaries: DICTS.map(([code, name, stored]): WizardDictionaryView => {
      const file = files.get(code);
      if (!stored) return { code, name, stored, file: '', summary: `Wyliczany z nakładki: ${elements} elementów CES`, rows: elements, errors: 0, issues: [], lines: [] };
      if (!file) return { code, name, stored, file: '', summary: '', rows: 0, errors: 0, issues: [], lines: [] };
      const bad = code === 'Milestones';
      return {
        code, name, stored, file, summary: `${bad ? 'Błędy w pliku' : '12 nowych'} · 12 wierszy w pliku`, rows: 12, errors: bad ? 1 : 0,
        issues: bad ? [{ level: 'error', message: 'Wiersz 4: data kamienia milowego poza harmonogramem', element: 'MS-04' }] : [{ level: 'warning', message: 'Wiersz 9: brak CAM – przypisz w strukturze', element: 'WP-09' }],
        lines: ['+ WP-01', '+ WP-02', '+ WP-03', '~ WP-04: CAM Nowak → Kowalska'],
      };
    }),
    message,
  };
}

export const wizardMocks: Record<string, MockHandler> = {
  'Wizard.Start': () => {
    files.clear();
    return {
      types: [
        { value: 'fixedPrice', label: 'Fixed Price', description: 'Kontrakt o stałej cenie – EV wg postępu prac' },
        { value: 'costPlus', label: 'Cost Plus', description: 'Rozliczenie kosztów z narzutem – EV = ACWP' },
        { value: 'internal', label: 'Wewnętrzny', description: 'Program wewnętrzny (R&D) – bez rozliczenia z klientem' },
      ],
      currencySets: [
        { value: 'PLN', label: 'PLN – koszty w złotych', description: null },
        { value: 'USD', label: 'USD – koszty w dolarach', description: null },
      ],
      runTemplates: [
        { value: 'STD', label: 'Standardowy (tygodniowy)', description: null },
        { value: 'CP', label: 'Cost Plus – miesięczny', description: null },
      ],
      defaultRun: { fixedPrice: 'STD', costPlus: 'CP', internal: 'STD' },
      mappingInfo: 'Mapowanie P1S: 1 842 elementów (PZLPROD, stan 2026-12-01).',
      problem: null,
    };
  },
  'Wizard.CheckBasics': (params) => {
    const { code, name, type } = params as { code: string; name: string; type: string };
    const c = normalize(code);
    return { code: c, issues: basics(c, name, type), folderPreview: c ? `\\\\srv-ev\\Programy\\${c}\\{Import, Raporty, Przebiegi}` : '' };
  },
  'Wizard.ImportObjectives': () => {
    const nodes = mockObjectives('M28').map((n) => ({ ...n, nodeId: null, version: null, key: -n.key, parentKey: n.parentKey == null ? null : -n.parentKey }));
    return { done: true, message: `Wczytano CES_export.xlsx: ${nodes.filter((n) => !n.isVirtual).length} elementów CES.`, nodes, added: nodes.length };
  },
  'Wizard.ValidateObjectives': (params) => {
    const nodes = (params as { nodes: PoNode[] }).nodes;
    const issues: ObjectivesIssue[] = [];
    if (!nodes.some((n) => !n.isVirtual)) issues.push({ level: 'error', message: 'Nakładka nie zawiera żadnego elementu CES', element: 'Performance Objectives' });
    for (const n of nodes) if (n.wbsElement?.toUpperCase().startsWith('S70')) issues.push({ level: 'error', message: 'Element CES należy już do nakładki programu S70', element: n.wbsElement });
    return issues;
  },
  'Wizard.Dictionaries': (params) => dictionaries((params as { nodes: PoNode[] }).nodes),
  'Wizard.LoadDictionary': (params) => {
    const { dictionary, nodes } = params as { dictionary: string; nodes: PoNode[] };
    files.set(dictionary, `${dictionary}.xlsx`);
    return dictionaries(nodes, `Wczytano „${DICTS.find((d) => d[0] === dictionary)?.[1]}”: ${dictionary}.xlsx.`);
  },
  'Wizard.LoadWorkbook': (params) => {
    files.set('WpCam', 'slowniki.xlsx · arkusz „WP i CAM”');
    files.set('ScheduleBudget', 'slowniki.xlsx · arkusz „Harmonogram i budżet”');
    return dictionaries((params as { nodes: PoNode[] }).nodes, 'Wczytano arkusze: WP i CAM, Harmonogram i budżet.');
  },
  'Wizard.RemoveDictionary': (params) => {
    const { dictionary, nodes } = params as { dictionary: string; nodes: PoNode[] };
    files.delete(dictionary);
    return dictionaries(nodes);
  },
  'Wizard.DownloadTemplate': (params) => ({ done: true, message: `Zapisano szablon ${normalize((params as { code: string }).code) || 'Program'}_slowniki_programu.xlsx.`, path: 'C:\\tmp\\szablon.xlsx' }),
  'Wizard.Folders': (params) => {
    const c = normalize((params as { code: string }).code);
    const it = `Proszę o nadanie dostępu do folderu \\\\srv-ev\\Programy\\${c || '<KOD>'} dla CAM programu (odczyt) i zespołu EV (zapis).`;
    return c
      ? { preview: `\\\\srv-ev\\Programy\\${c}\n  Import\n  Raporty\n  Przebiegi`, itRequest: it, checks: [{ level: 'ok', message: 'Folder programu nie istnieje – zostanie utworzony', element: null }] }
      : { preview: '', itRequest: it, checks: [{ level: 'error', message: 'Podaj kod programu w kroku 1', element: 'Kod' }] };
  },
  'Wizard.Summary': (params) => {
    const { code, name, nodes } = params as { code: string; name: string; nodes: PoNode[] };
    const c = normalize(code);
    const byKey = new Map(nodes.map((n) => [n.key, n]));
    const depth = (n: PoNode): number => (n.parentKey == null ? 0 : 1 + depth(byKey.get(n.parentKey)!));
    const rows = nodes.slice(0, 40).map((n, i) => ({
      depth: depth(n), name: n.name, isVirtual: n.isVirtual, wbsElement: n.wbsElement, p1s: n.legacyWbs ?? '', wps: n.isVirtual ? '' : `WP-${String(i + 1).padStart(2, '0')}`,
      cams: n.isVirtual ? '' : i % 2 ? 'Kowalska A.' : 'Nowak J.', bacHours: n.isVirtual ? 0 : 120 + i * 10, bacMaterial: n.isVirtual ? 0 : 15000 + i * 500,
      start: n.isVirtual ? null : '2027-01', finish: n.isVirtual ? null : '2027-12', gap: !n.isVirtual && i % 7 === 3 ? 'brak budżetu' : null,
    }));
    return {
      text: `${c} · ${name.trim()} · Fixed Price · folder \\\\srv-ev\\Programy\\${c}`,
      checks: [
        { level: 'ok', message: `Performance Objectives: ${nodes.filter((n) => !n.isVirtual).length} elementów CES, ${nodes.filter((n) => n.isVirtual).length} węzłów wirtualnych`, element: null },
        { level: 'ok', message: 'Mapowanie P1S: wszystkie elementy z Legacy WBS', element: null },
        { level: 'warning', message: 'WP bez budżetu: WP-04, WP-11', element: 'baza analityczna' },
      ],
      rows,
      byCam: [
        { cam: 'Nowak J.', wps: 14, bacHours: 2140, bacMaterial: 251000, start: '2027-01', finish: '2027-12' },
        { cam: 'Kowalska A.', wps: 12, bacHours: 1980, bacMaterial: 232000, start: '2027-02', finish: '2027-11' },
      ],
      totals: 'Sumy kontrolne: 26 WP · BAC HOURS 4 120,00 h · BAC MATERIAL 483 000,00 PLN · CAM: 2',
      currency: 'PLN',
    };
  },
  'Wizard.ExportAnalytic': (params) => ({ done: true, message: `Zapisano ${normalize((params as { code: string }).code)}_baza_analityczna.xlsx.`, path: 'C:\\tmp\\baza.xlsx' }),
  'Wizard.Create': (params) => {
    const { code, name, type } = params as { code: string; name: string; type: string };
    const c = normalize(code);
    const issues = basics(c, name, type);
    if (issues.length) return { created: false, code: c, steps: [], issues, message: 'Program nie został utworzony – popraw błędy (ERROR) poniżej.' };
    EXISTING.push(c);
    return {
      created: true, code: c, issues: [],
      steps: ['Program zapisany w bazie', 'Performance Objectives zapisane', 'Słowniki programu wczytane', `Folder \\\\srv-ev\\Programy\\${c} utworzony`],
      message: `Program ${c} utworzony.`,
    };
  },
};
