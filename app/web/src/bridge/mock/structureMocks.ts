import type { PoNode } from '../contracts/objectives';
import type { StructureColumn, StructureGridRow, StructureGroup, StructureRow, StructureView } from '../contracts/structure';
import type { MockHandler } from './mockTransport';
import { mockObjectives } from './objectivesMocks';

// Atrapa tabeli struktury: węzły nakładki (objectivesMocks) z rozwinięciem P1S (2 elementy pod każdym elementem z P1S),
// WP, CAM, budżety i wskaźniki z liczb pseudolosowych (stałe między odświeżeniami); zapis komórek – w pamięci.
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
  col('CostCategory', 'Cost Category', 'WBS Attributes', 140, 'category', false),
  col('Mpk', 'MPK', 'WBS Attributes', 120, 'mpk', false),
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

function p1sValues(id: string, index: number): Record<string, unknown> {
  if (!values.has(id)) {
    const s = seed(id);
    const wp = index === 0 || s % 3 === 0;
    const hours = wp ? 400 + (s % 4000) : 0;
    const bac = wp ? hours * 180 + (s % 9000) : 0;
    values.set(id, {
      wp: wp ? id.slice(4) : null, cam: wp && s % 5 !== 0 ? people[s % people.length]!.value : null, costCategory: wp ? categories[s % 3]!.value : null,
      mpk: wp ? mpks[s % mpks.length]!.value : null, start: wp ? '2025-0' + (1 + (s % 9)) + '-01' : null, finish: wp ? '2027-1' + (s % 3) + '-15' : null,
      bacHours: hours, bacMaterial: wp ? (s % 50) * 1000 : 0, bac,
      actualStart: wp && s % 2 === 0 ? '2025-04-0' + (1 + (s % 8)) : null, status: wp ? (s % 2 === 0 ? 'w toku' : 'nie rozpoczęty') : null,
      opsBacHours: hours * 0.92, evHours: hours * ((s % 70) / 100), percentComplete: s % 70,
      materialValue: wp ? (s % 40) * 1200 : null, actualMaterial: wp ? (s % 20) * 900 : null,
      pvCost: bac * 0.45, evCost: bac * ((s % 70) / 100), acwp: bac * ((s % 80) / 100), cpi: (s % 70) / Math.max(1, s % 80) || null,
      camTone: wp ? ['ok', 'info', null, 'warn', null][s % 5] : null, camEstimate: null,
    });
  }
  return values.get(id)!;
}

function base(id: string, parentId: string | null, depth: number, kind: 'objective' | 'p1s', name: string, extra: Partial<StructureRow> = {}): StructureRow {
  return {
    id, parentId, depth, kind, nodeKey: null, isVirtual: false, name, wbsElement: null, p1s: null, note: null, isGreyed: false, wp: null, cam: null, costCategory: null,
    wps: [], gap: null, hasChildren: false, status: null, camEstimate: null, camTone: null, ...extra,
  };
}

const sum = (rows: StructureRow[], key: string) => rows.reduce((t, r) => t + (Number(r[key]) || 0), 0);
const numeric = ['bacHours', 'bacMaterial', 'bac', 'opsBacHours', 'evHours', 'materialValue', 'actualMaterial', 'pvCost', 'evCost', 'acwp'];

function view(code: string): StructureView {
  const nodes = mockObjectives(code);
  const rows: StructureGridRow[] = [];
  const emit = (node: PoNode, parentId: string | null, depth: number): StructureRow[] => {
    const id = `po:${node.key}`;
    const row = base(id, parentId, depth, 'objective', node.name, { nodeKey: node.key, isVirtual: node.isVirtual, wbsElement: node.wbsElement, p1s: node.legacyWbs });
    const entry: StructureGridRow = { row, editable: ['Name', 'P1s'] };
    rows.push(entry);
    const leaves: StructureRow[] = [];
    for (const child of nodes.filter((n) => n.parentKey === node.key).sort((a, b) => a.sortOrder - b.sortOrder)) leaves.push(...emit(child, id, depth + 1));
    if (node.legacyWbs && !node.isVirtual) {
      ['montaż', 'materiały'].forEach((suffix, i) => {
        const code1 = `${node.legacyWbs}.${10 + i}`;
        const pid = `p1s:${code1}`;
        const v = p1sValues(pid, i);
        const p = base(pid, id, depth + 1, 'p1s', `${node.name} – ${suffix}`, { p1s: code1, ...v } as Partial<StructureRow>);
        p.gap = p.wp && !p.cam ? 'WP bez CAM' : null;
        p.wps = p.wp ? [p.wp] : [];
        rows.push({ row: p, editable: ['Wp', 'Cam', 'CostCategory', 'Mpk', ...(p.wp ? ['Start', 'Finish', 'BacHours', 'BacMaterial', 'Bac', 'ActualStart', 'ActualFinish'] : [])] });
        leaves.push(p);
      });
    }
    for (const key of numeric) row[key] = sum(leaves, key);
    row.hasChildren = leaves.length > 0;
    row.gap = !node.isVirtual && !leaves.some((l) => l.wp) && node.legacyWbs ? 'element bez WP' : null;
    return leaves;
  };
  for (const root of nodes.filter((n) => n.parentKey == null).sort((a, b) => a.sortOrder - b.sortOrder)) emit(root, null, 0);
  const all = rows.filter((r) => r.row.kind === 'p1s').map((r) => r.row);
  return {
    rows, columns, groups, lookups: { cam: people, category: categories, mpk: mpks }, nodes: nodes.map((n) => ({ ...n })), currency: 'PLN', costsError: null, mappingInfo: '',
    summary: { wps: all.filter((r) => r.wp).length, cams: new Set(all.map((r) => r.cam).filter(Boolean)).size, elementsWithoutWp: rows.filter((r) => r.row.gap === 'element bez WP').length, wpsWithoutBudget: 0 },
    readAt: new Date().toISOString(),
  };
}

export const structureMocks: Record<string, MockHandler> = {
  'Projects.GetStructure': (params) => view((params as { code: string }).code),
  'Projects.SaveStructureCells': (params) => {
    const { code, edits } = params as { code: string; edits: Array<{ rowId: string; changes: Record<string, string | null> }> };
    const results = edits.map(({ rowId, changes }) => {
      const v = values.get(rowId);
      if (!v) return { id: rowId, saved: false, message: 'Wiersza nie ma już w strukturze – odśwież tabelę.' };
      for (const [key, value] of Object.entries(changes)) {
        const f = key.charAt(0).toLowerCase() + key.slice(1);
        if (key === 'Wp') v.wp = value === 'true' ? rowId.slice(4) : null;
        else if (numeric.includes(f)) v[f] = value == null ? 0 : Number(value.replace(',', '.'));
        else v[f] = value;
      }
      return { id: rowId, saved: true, message: `Zapisano ${Object.keys(changes).join(', ')}` };
    });
    return { results, view: view(code) };
  },
};
