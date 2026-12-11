import type { PoNode } from '../contracts/objectives';
import type { NewElementCandidate, StructureColumn, StructureGridRow, StructureGroup, StructureRow, StructureView } from '../contracts/structure';
import type { MockHandler } from './mockTransport';
import { mockObjectives } from './objectivesMocks';

// Atrapa tabeli struktury: węzły nakładki (objectivesMocks) z rozwinięciem P1S (2 elementy pod każdym elementem z P1S),
// WP, CAM, budżety i wskaźniki z liczb pseudolosowych (stałe między odświeżeniami); zapis komórek – w pamięci.
// WP na każdym poziomie (jeden na ścieżce drzewa): węzeł bez kodu P1S ma numer wirtualny V-NodeId; „Kabina i wyposażenie”
// ma WP wirtualny. Kandydaci: elementy PSP z ACTUALS spoza nakładki (M28-0101.5, M28-0201.5).
const groups: StructureGroup[] = [
  { name: 'WBS Attributes', collapsed: false, description: 'Atrybuty elementu WBS: drzewo nakładki z rozwinięciem P1S, braki, pakiet pracy, CAM, kategoria, MPK.' },
  { name: 'Baseline', collapsed: false, description: 'Baseline WP – wpisywane: daty planowane, budżet godzin, materiałów i kosztów.' },
  { name: 'Schedule', collapsed: true, description: 'Harmonogram: daty rzeczywiste, prognoza i stan.' },
  { name: 'Operational EV', collapsed: true, description: 'Godziny z AHD (PZLPROD) i wskaźniki godzinowe.' },
  { name: 'Materials', collapsed: true, description: 'Materiały z vAPD.' },
  { name: 'Financial EV', collapsed: true, description: 'Koszty: BCWS, BCWP, ACWP, odchylenia, wskaźniki, prognoza.' },
];
const col = (key: string, header: string, group: string, width: number, editor: StructureColumn['editor'] = null, right = true, mono = false): StructureColumn => ({
  key, header, group, description: header, width, mono, right, editor,
});
const columns: StructureColumn[] = [
  col('Name', 'WBS Name', 'WBS Attributes', 360, 'text', false),
  col('Gaps', 'Braki', 'WBS Attributes', 60, null, false),
  col('WbsElement', 'CES Element', 'WBS Attributes', 130, null, false, true),
  col('P1s', 'Legacy Element (P1S)', 'WBS Attributes', 160, 'text', false, true),
  col('Wp', 'WP', 'WBS Attributes', 50, 'check', false),
  col('Cam', 'CAM', 'WBS Attributes', 170, 'cam', false),
  col('CamHours', 'CAM Hours', 'WBS Attributes', 150, 'cam', false),
  col('CamMaterials', 'CAM Materials', 'WBS Attributes', 150, 'cam', false),
  col('CamMaterialOverhead', 'CAM Materials Overhead', 'WBS Attributes', 150, 'cam', false),
  col('CamOther', 'CAM Other', 'WBS Attributes', 150, 'cam', false),
  col('CostCategory', 'Cost Category', 'WBS Attributes', 140, 'category', false),
  col('Mpk', 'MPK', 'WBS Attributes', 120, 'mpk', false),
  col('TaskWeight', 'Task Weight', 'WBS Attributes', 90, 'number'),
  col('TaskPercent', '% Complete (Tasks)', 'WBS Attributes', 130, 'number'),
  col('CamEstimate', 'Estymacja CAM', 'WBS Attributes', 220, null, false),
  col('Start', 'Baseline Start', 'Baseline', 110, 'date', false, true),
  col('Finish', 'Baseline Finish', 'Baseline', 110, 'date', false, true),
  col('BacHours', 'BAC Hours', 'Baseline', 110, 'number'),
  col('BacMaterial', 'BAC Material', 'Baseline', 120, 'number'),
  col('Bac', 'BAC Cost', 'Baseline', 120, 'number'),
  col('ActualStart', 'Actual Start', 'Schedule', 110, 'date', false, true),
  col('ActualFinish', 'Actual Finish', 'Schedule', 110, 'date', false, true),
  col('Status', 'Status', 'Schedule', 110, null, false),
  col('OpsBacHours', 'TECH Hours', 'Operational EV', 110),
  col('EvHours', 'BCWP Hours', 'Operational EV', 110),
  col('PercentComplete', '% Complete', 'Operational EV', 90),
  col('MaterialValue', 'Material Value', 'Materials', 120),
  col('ActualMaterial', 'Material Delivered', 'Materials', 130),
  col('PvCost', 'BCWS', 'Financial EV', 120),
  col('EvCost', 'BCWP', 'Financial EV', 120),
  col('Acwp', 'ACWP', 'Financial EV', 120),
  col('Cpi', 'CPI', 'Financial EV', 80),
];
const people = [['1001', 'Anna Nowak'], ['1002', 'Jan Kowalski'], ['1003', 'Piotr Wiśniewski'], ['1004', 'Marta Zielińska'], ['1005', 'Krzysztof Duda']].map(([value, label]) => ({ value: value!, label: label! }));
const categories = ['Labor', 'Material', 'Subcontract', 'Tooling', 'Other'].map((v) => ({ value: v, label: v }));
const mpks = ['W-301 Montaż', 'W-302 Struktury', 'W-410 Awionika', 'W-520 Malarnia'].map((v) => ({ value: v.split(' ')[0]!, label: v }));

const values = new Map<string, Record<string, unknown>>();
const seed = (text: string) => [...text].reduce((h, c) => (h * 31 + c.charCodeAt(0)) >>> 0, 7);

const schedule = ['Start', 'Finish', 'BacHours', 'BacMaterial', 'Bac', 'ActualStart', 'ActualFinish'];

function p1sValues(id: string, index: number, inherited: boolean): Record<string, unknown> {
  if (!values.has(id)) {
    const s = seed(id);
    const wp = !inherited && (index === 0 || s % 3 === 0);
    const hours = wp ? 400 + (s % 4000) : 0;
    const bac = wp ? hours * 180 + (s % 9000) : 0;
    values.set(id, {
      wp: wp ? id.slice(4) : null, cam: wp && s % 5 !== 0 ? people[s % people.length]!.value : null,
      camMaterials: wp && s % 4 === 0 ? people[(s + 1) % people.length]!.value : null, costCategory: wp ? categories[s % 3]!.value : null,
      mpk: wp ? mpks[s % mpks.length]!.value : null, start: wp ? '2025-0' + (1 + (s % 9)) + '-01' : null, finish: wp ? '2027-1' + (s % 3) + '-15' : null,
      bacHours: hours, bacMaterial: wp ? (s % 50) * 1000 : 0, bac,
      actualStart: wp && s % 2 === 0 ? '2025-04-0' + (1 + (s % 8)) : null, status: wp ? (s % 2 === 0 ? 'w toku' : 'nie rozpoczęty') : null,
      opsBacHours: hours * 0.92, evHours: hours * ((s % 70) / 100), percentComplete: s % 70,
      materialValue: wp ? (s % 40) * 1200 : null, actualMaterial: wp ? (s % 20) * 900 : null,
      pvCost: bac * 0.45, evCost: bac * ((s % 70) / 100), acwp: bac * ((s % 80) / 100), cpi: (s % 70) / Math.max(1, s % 80) || null,
      camTone: wp ? ['ok', 'crit'][s % 2] : null,
      camEstimate: wp ? (s % 3 === 0 ? 'Zatwierdzona' : 'Wysłana') : null, camEntered: wp ? (s % 3 === 0 ? '2/2' : '1/2') : null,
    });
  }
  return values.get(id)!;
}

function base(id: string, parentId: string | null, depth: number, kind: 'objective' | 'p1s', name: string, extra: Partial<StructureRow> = {}): StructureRow {
  return {
    id, parentId, depth, kind, nodeKey: null, isVirtual: false, name, wbsElement: null, p1s: null, note: null, isGreyed: false, wp: null, cam: null, costCategory: null,
    wps: [], gap: null, hasChildren: false, status: null, camEstimate: null, camTone: null, wpKey: null, inheritedWp: null, sameCodeAs: null, ...extra,
  };
}

const sum = (rows: StructureRow[], key: string) => rows.reduce((t, r) => t + (Number(r[key]) || 0), 0);
const numeric = ['bacHours', 'bacMaterial', 'bac', 'opsBacHours', 'evHours', 'materialValue', 'actualMaterial', 'pvCost', 'evCost', 'acwp'];

/** WP węzła nakładki (zapis w atrapie): numer wirtualny / kod P1S → pola WP. */
const nodeWps = new Map<string, Record<string, unknown>>();
const candidatesOf = new Map<string, Array<[string, string, number, string | null]>>();

function nodeValues(id: string, wpKey: string | null, preset: boolean): Record<string, unknown> {
  if (!nodeWps.has(id)) nodeWps.set(id, preset ? { wp: wpKey, camEstimate: 'Brakuje 1 z 2 · cykl 2026-12', camTone: 'crit', camEntered: '1/2', cam: '1002', costCategory: 'Labor', mpk: 'W-301', start: '2025-02-01', finish: '2027-06-30', bacHours: 6400, bacMaterial: 180000, bac: 1_350_000 } : { wp: null });
  return nodeWps.get(id)!;
}

function view(code: string): StructureView {
  const nodes = mockObjectives(code);
  const rows: StructureGridRow[] = [];
  const firstRoot = nodes.find((n) => n.parentKey == null && n.isVirtual)?.key;
  const emit = (node: PoNode, parentId: string | null, depth: number, inherited: string | null): StructureRow[] => {
    const id = `po:${node.key}`;
    const wpKey = node.legacyWbs || (node.nodeId != null ? `V-${node.nodeId}` : null);
    const own = nodeValues(id, wpKey, node.key === firstRoot);
    const row = base(id, parentId, depth, 'objective', node.name, { nodeKey: node.key, isVirtual: node.isVirtual, wbsElement: node.wbsElement, p1s: node.legacyWbs, wpKey, inheritedWp: inherited });
    const entry: StructureGridRow = { row, editable: ['Name', 'P1s'] };
    rows.push(entry);
    const below = (own.wp as string | null) ?? inherited;
    const leaves: StructureRow[] = [];
    for (const child of nodes.filter((n) => n.parentKey === node.key).sort((a, b) => a.sortOrder - b.sortOrder)) leaves.push(...emit(child, id, depth + 1, below));
    if (node.legacyWbs && !node.isVirtual) {
      ['montaż', 'materiały'].forEach((suffix, i) => {
        const code1 = `${node.legacyWbs}.${10 + i}`;
        const pid = `p1s:${code1}`;
        const v = p1sValues(pid, i, below !== null);
        const p = base(pid, id, depth + 1, 'p1s', `${node.name} – ${suffix}`, { p1s: code1, wpKey: code1, inheritedWp: below, ...v } as Partial<StructureRow>);
        p.gap = p.wp && !p.cam ? 'WP bez CAM' : p.wp && below ? `WP pod WP ${below}` : null;
        p.wps = p.wp ? [p.wp] : [];
        const canWp = p.wp !== null || below === null;
        rows.push({ row: p, editable: canWp ? ['Wp', 'Cam', 'CamHours', 'CamMaterials', 'CamMaterialOverhead', 'CamOther', 'CostCategory', 'Mpk', ...(p.wp ? schedule : [])] : [] });
        leaves.push(p);
      });
    }
    for (const key of numeric) row[key] = sum(leaves, key);
    if (own.wp) Object.assign(row, own, { wp: own.wp });
    const wps = [...new Set([...(own.wp ? [own.wp as string] : []), ...leaves.flatMap((l) => l.wps)])];
    row.wps = wps;
    row.hasChildren = leaves.length > 0 || nodes.some((n) => n.parentKey === node.key);
    row.gap = below === null && !wps.length && node.legacyWbs ? 'element bez WP' : null;
    const canWp = wpKey !== null && (own.wp != null || (inherited === null && wps.length === 0));
    if (canWp) entry.editable.push('Wp', 'Cam', 'CamHours', 'CamMaterials', 'CamMaterialOverhead', 'CamOther', 'CostCategory', 'Mpk', ...(own.wp ? schedule : []));
    return leaves;
  };
  for (const root of nodes.filter((n) => n.parentKey == null).sort((a, b) => a.sortOrder - b.sortOrder)) emit(root, null, 0, null);
  const all = rows.map((r) => r.row).filter((r) => r.wp);
  if (!candidatesOf.has(code)) candidatesOf.set(code, [['M28-0101', 'M28-0101.5', 12_400, 'Kabina – oprzyrządowanie'], ['M28-0201', 'M28-0201.5', 48_250, 'Skrzydło – próby'], ['M28-0201', 'M28-0201.6', 3_100, null]]);
  const known = new Set(nodes.map((n) => n.wbsElement?.toUpperCase()));
  const candidates: NewElementCandidate[] = candidatesOf.get(code)!.filter(([, wbs]) => !known.has(wbs)).flatMap(([parent, wbs, acwp, name]) => {
    const node = nodes.find((n) => n.wbsElement === parent);
    return node ? [{ wbsElement: wbs, parentKey: node.key, parentName: node.name, acwp, hours: Math.round(acwp / 180), name }] : [];
  });
  return {
    rows, columns, groups, lookups: { cam: people, category: categories, mpk: mpks }, nodes: nodes.map((n) => ({ ...n })), currency: 'PLN', costsError: null, mappingInfo: '',
    summary: { wps: all.length, cams: new Set(all.map((r) => r.cam).filter(Boolean)).size, elementsWithoutWp: rows.filter((r) => r.row.gap === 'element bez WP').length, wpsWithoutBudget: 0 },
    readAt: new Date().toISOString(), candidates,
  };
}

export const structureMocks: Record<string, MockHandler> = {
  'Projects.GetStructure': (params) => view((params as { code: string }).code),
  'Projects.CamEstimates': (params) => {
    const { rowId } = params as { code: string; rowId: string };
    return {
      wp: rowId.replace(/^.*?(\d+)$/, '$1'), name: 'Pakiet roboczy (atrapa)', cycle: '2026-12', state: 'Wysłana – czeka na zatwierdzenie', entered: '1/2',
      parts: [
        {
          cam: 'Anna Nowak', part: 'robocizna', status: 'Wysłana', currency: 'PLN', finish: '2027-06-30', submitted: '2026-12-05 10:14 – Anna Nowak',
          reviewed: null, note: null,
          lines: [
            { label: 'Godziny ETC', year: 2026, value: 120 }, { label: 'Godziny ETC', year: 2027, value: 480 },
            { label: 'Inne koszty', year: 2027, value: 15000 },
          ],
          history: [
            { when: '2026-12-04 15:02', by: 'Anna Nowak', status: 'Szkic', summary: 'zapisana (godziny 2027: 0 → 480)', comment: null },
            { when: '2026-12-05 10:14', by: 'Anna Nowak', status: 'Wysłana', summary: 'wysłana do Finansów', comment: null },
          ],
        },
        { cam: 'Jan Kowalski', part: 'materiały', status: 'Do uzupełnienia', currency: 'PLN', finish: null, submitted: null, reviewed: null, note: null, lines: [], history: [] },
      ],
    };
  },
  'Projects.SaveStructureCells': (params) => {
    const { code, edits } = params as { code: string; edits: Array<{ rowId: string; changes: Record<string, string | null> }> };
    const results = edits.map(({ rowId, changes }) => {
      const v = values.get(rowId) ?? nodeWps.get(rowId);
      if (!v) return { id: rowId, saved: false, message: 'Wiersza nie ma już w strukturze – odśwież tabelę.' };
      for (const [key, value] of Object.entries(changes)) {
        const f = key.charAt(0).toLowerCase() + key.slice(1);
        if (key === 'Wp') v.wp = value === 'true' ? wpKeyOf(code, rowId) : null;
        else if (numeric.includes(f)) v[f] = value == null ? 0 : Number(value.replace(',', '.'));
        else v[f] = value;
      }
      return { id: rowId, saved: true, message: `Zapisano ${Object.keys(changes).join(', ')}` };
    });
    return { results, view: view(code) };
  },
  'Projects.ExportStructure': (params) => ({ done: true, message: 'Zapisano – 84 wierszy struktury.', path: `C:\\Users\\demo\\${(params as { code: string }).code}_struktura.xlsx` }),
  'Projects.ReadStructureFile': (params) => ({
    done: true, message: `${(params as { code: string }).code}_struktura.xlsx: zmiany w 3 wierszach.`, token: 'demo', fileName: 'M28_struktura.xlsx', fileRows: 84, rows: 3, newWps: 1, cams: 2, categories: 0, budgets: 1,
    problems: ['UWAGA AC-AF.9: brak elementu w strukturze programu – pominięty'],
  }),
  'Projects.ApplyStructureFile': (params) => ({ results: [{ id: 'file', saved: true, message: 'Zapisano 3 wiersze z pliku' }], view: view((params as { code: string }).code) }),
  'Projects.ReadObjectivesFile': (params) => {
    const { mode, nodes } = params as { mode: 'add' | 'replace'; nodes: PoNode[] };
    if (mode === 'replace') return { done: true, message: `Wczytano M28_PO.xlsx: ${nodes.length} węzłów (węzły wirtualne i ręczne zmiany nie są przenoszone) – zapisz strukturę.`, nodes, added: nodes.length };
    if (nodes.some((n) => n.wbsElement === 'M28-0204')) return { done: false, message: 'Plik M28_PO.xlsx nie zawiera nowych elementów – struktura bez zmian.', nodes: null, added: 0 };
    const avionics = nodes.find((n) => n.wbsElement === 'M28-0203')?.parentKey ?? null;
    const added: PoNode = { ...nodes.find((n) => n.wbsElement === 'M28-0203')!, key: -9001, nodeId: null, version: 0, parentKey: avionics, sortOrder: 99, wbsElement: 'M28-0204', name: 'Szkolenie załóg', legacyWbs: null };
    return { done: true, message: 'Dołożono 1 elementów – zapisz strukturę.', nodes: [...nodes, added], added: 1 };
  },
  'Projects.ImportSources': () => ({ done: true, message: 'Import źródeł programu #412: ACTUALS 2 pliki, P1S 1 plik – bez błędów.', path: null }),
  'Projects.AcwpScope': (params) => {
    const { column, rowId } = params as { rowId: string; column: string };
    const kind = ({ AcwpLabor: 'Hours', AcwpMaterial: 'Materials', AcwpMaterialOverhead: 'Materials Overhead', AcwpOther: 'Other' } as Record<string, string>)[column] ?? null;
    return { kind, wbsElements: ['AC-I39.1.01.01', 'AC-I39.1.01.02'], scope: `wiersz ${rowId}` };
  },
};

function wpKeyOf(code: string, rowId: string): string | null {
  if (rowId.startsWith('p1s:')) return rowId.slice(4);
  const node = mockObjectives(code).find((n) => `po:${n.key}` === rowId);
  return node ? node.legacyWbs || `V-${node.nodeId}` : null;
}
