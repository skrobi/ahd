import type { ObjectivesIssue, PoNode, StructureTask } from '../contracts/objectives';
import type { MockHandler } from './mockTransport';

// Nakładka testowa M28: węzły wirtualne (kabina, płatowiec, awionika) i elementy CES z P1S.
const store = new Map<string, PoNode[]>();
const taskStore = new Map<string, StructureTask[]>();
let nextId = 5000;

function node(key: number, parentKey: number | null, sortOrder: number, name: string, wbs: string | null, p1s: string | null = null): PoNode {
  return {
    key, nodeId: key, version: 1, parentKey, sortOrder, level: 1, isVirtual: wbs === null, projectDefinition: wbs ? wbs.split('.')[0]! : null, wbsElement: wbs, name,
    personResponsible: null, profitCenter: null, legacyWbs: p1s, performanceObligation: null, sacObjNumber: null, isStatistical: false, isAcctAsstElement: false,
  };
}

function sample(): PoNode[] {
  const nodes: PoNode[] = [];
  let key = 100;
  const add = (parent: number | null, name: string, wbs: string | null, p1s: string | null = null) => {
    const order = nodes.filter((n) => n.parentKey === parent).length;
    const n = node(++key, parent, order, name, wbs, p1s);
    nodes.push(n);
    return n.key;
  };
  const cabin = add(null, 'Kabina i wyposażenie', null);
  const frame = add(cabin, 'Struktura kabiny', 'M28-0101', 'AC-CAB.6');
  ['Podłoga kabiny', 'Ściany boczne', 'Drzwi pasażerskie', 'Okna i owiewki'].forEach((n, i) => add(frame, n, `M28-0101.${i + 1}`, `AC-CAB.6.${30 + i}`));
  const seats = add(cabin, 'Fotele i wnętrze', 'M28-0102', 'AC-CAB.7');
  ['Fotele pilotów', 'Fotele pasażerskie', 'Wykładziny'].forEach((n, i) => add(seats, n, `M28-0102.${i + 1}`, `AC-CAB.7.${10 + i}`));
  const avionics = add(null, 'Awionika – modernizacja', null);
  const cockpit = add(avionics, 'Kokpit szklany', 'M28-0201', 'AC-AV.2');
  ['Wyświetlacze PFD/MFD', 'Integracja systemów', 'Okablowanie kokpitu', 'Oprogramowanie FMS'].forEach((n, i) => add(cockpit, n, `M28-0201.${i + 1}`, `AC-AV.2.${i + 1}`));
  const radio = add(avionics, 'Łączność i nawigacja', 'M28-0202', 'AC-AV.3');
  ['Radiostacje VHF', 'Transponder Mode S', 'GPS / SBAS'].forEach((n, i) => add(radio, n, `M28-0202.${i + 1}`, `AC-AV.3.${i + 1}`));
  add(avionics, 'Testy naziemne awioniki', 'M28-0203');
  const airframe = add(null, 'Płatowiec', 'M28-0300', 'AC-AF');
  ['Skrzydło – okucia', 'Usterzenie poziome', 'Podwozie główne', 'Malowanie'].forEach((n, i) => add(airframe, n, `M28-03${String(i + 1).padStart(2, '0')}`, `AC-AF.${i + 1}`));
  ['Certyfikacja EASA', 'Dokumentacja techniczna', 'Zarządzanie programem', 'Koszty ogólne projektu'].forEach((n, i) => add(null, n, `M28-09${String(i + 1).padStart(2, '0')}`));
  return nodes;
}

const validate = (nodes: PoNode[]): ObjectivesIssue[] => {
  const issues: ObjectivesIssue[] = [];
  for (const n of nodes) if (n.wbsElement?.toUpperCase() === 'S70-0101') issues.push({ level: 'error', message: 'Element CES należy już do nakładki programu S70', element: n.wbsElement });
  if (!nodes.some((n) => !n.isVirtual)) issues.push({ level: 'error', message: 'Nakładka nie zawiera żadnego elementu CES', element: 'Performance Objectives' });
  return issues;
};

/** Nakładka programu w atrapie (wspólna z atrapą tabeli struktury). */
export function mockObjectives(code: string): PoNode[] {
  if (!store.has(code)) store.set(code, sample());
  return store.get(code)!;
}

export const objectivesMocks: Record<string, MockHandler> = {
  'Projects.GetObjectives': (params) => {
    const { code } = params as { code: string };
    if (!store.has(code)) store.set(code, sample());
    return { nodes: store.get(code)!.map((n) => ({ ...n })), mappingInfo: '', tasks: (taskStore.get(code) ?? []).map((t) => ({ ...t })) };
  },
  'Projects.ValidateObjectives': (params) => validate((params as { nodes: PoNode[] }).nodes),
  'Projects.SaveObjectives': (params) => {
    const { code, nodes } = params as { code: string; nodes: PoNode[] };
    const issues = validate(nodes);
    if (issues.some((i) => i.level === 'error')) return { saved: false, issues, conflict: null, added: 0, updated: 0, removed: 0 };
    const before = new Map((store.get(code) ?? []).map((n) => [n.key, JSON.stringify(n)]));
    const added = nodes.filter((n) => n.nodeId == null).length;
    const updated = nodes.filter((n) => n.nodeId != null && before.get(n.key) !== JSON.stringify(n)).length;
    const removed = [...before.keys()].filter((k) => !nodes.some((n) => n.key === k)).length;
    store.set(code, nodes.map((n) => (n.nodeId == null ? { ...n, nodeId: ++nextId, key: nextId, version: 1 } : n)));
    // klucze nowych węzłów → identyfikatory z bazy (jak po zapisie w C#)
    const remap = new Map<number, number>();
    nodes.forEach((n, i) => n.nodeId == null && remap.set(n.key, store.get(code)![i]!.key));
    store.set(code, store.get(code)!.map((n) => ({ ...n, parentKey: n.parentKey == null ? null : (remap.get(n.parentKey) ?? n.parentKey) })));
    // Zadania: rodzic – klucz węzła po zapisie; zadania pod usuniętymi węzłami odpadają.
    const tasks = (params as { tasks?: StructureTask[] }).tasks;
    if (tasks) {
      const keys = new Set(store.get(code)!.map((n) => n.key));
      taskStore.set(code, tasks
        .map((t) => ({ ...t, parentKey: t.parentKey == null ? null : (remap.get(t.parentKey) ?? t.parentKey) }))
        .filter((t) => t.parentKey == null || keys.has(t.parentKey))
        .map((t) => (t.taskId == null ? { ...t, taskId: ++nextId, key: nextId, version: 1 } : { ...t, version: (t.version ?? 0) + 1 })));
    }
    return { saved: true, issues, conflict: null, added, updated, removed };
  },
};
