// Edytor Performance Objectives – app/src/Modules/Projects (Models/PoNode.cs, Services/ObjectivesApi.cs).

/** PoNode.cs – węzeł nakładki: element CES albo węzeł wirtualny; key < 0 – nowy (bez nodeId). */
export type PoNode = {
  key: number;
  nodeId: number | null;
  version: number | null;
  parentKey: number | null;
  sortOrder: number;
  level: number;
  isVirtual: boolean;
  projectDefinition: string | null;
  wbsElement: string | null;
  name: string;
  personResponsible: string | null;
  profitCenter: string | null;
  legacyWbs: string | null;
  performanceObligation: string | null;
  sacObjNumber: string | null;
  isStatistical: boolean;
  isAcctAsstElement: boolean;
};

/**
 * StructureTask.cs – zadanie (Task) pod węzłem nakładki (parentKey – klucz węzła) albo wierszem P1S (parentP1s – kod); dokładnie jeden
 * rodzic; key < 0 – nowe (bez taskId). Daty RRRR-MM-DD. status – wyliczany w C# (tylko odczyt, nie wysyłany).
 */
export type StructureTask = {
  key: number;
  taskId: number | null;
  version: number | null;
  parentKey: number | null;
  parentP1s: string | null;
  sortOrder: number;
  name: string;
  weight: number;
  percentComplete: number;
  baselineStart: string | null;
  baselineFinish: string | null;
  actualStart: string | null;
  actualFinish: string | null;
  status?: string;
};

export type ObjectivesIssue = { level: 'error' | 'warning' | 'ok'; message: string; element: string | null };
export type ObjectivesSaveResult = { saved: boolean; issues: ObjectivesIssue[]; conflict: string | null; added: number; updated: number; removed: number };

export type ObjectivesMethods = {
  'Projects.GetObjectives': { params: { code: string }; result: { nodes: PoNode[]; mappingInfo: string; tasks: StructureTask[] } };
  /** tasks – zadania pod węzłami (brak – zadania bez zmian). */
  'Projects.ValidateObjectives': { params: { code: string; nodes: PoNode[]; tasks?: StructureTask[] }; result: ObjectivesIssue[] };
  'Projects.SaveObjectives': { params: { code: string; nodes: PoNode[]; tasks?: StructureTask[] }; result: ObjectivesSaveResult };
};
