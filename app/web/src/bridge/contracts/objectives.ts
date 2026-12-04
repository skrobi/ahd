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

export type ObjectivesIssue = { level: 'error' | 'warning' | 'ok'; message: string; element: string | null };
export type ObjectivesSaveResult = { saved: boolean; issues: ObjectivesIssue[]; conflict: string | null; added: number; updated: number; removed: number };

export type ObjectivesMethods = {
  'Projects.GetObjectives': { params: { code: string }; result: { nodes: PoNode[]; mappingInfo: string } };
  'Projects.ValidateObjectives': { params: { code: string; nodes: PoNode[] }; result: ObjectivesIssue[] };
  'Projects.SaveObjectives': { params: { code: string; nodes: PoNode[] }; result: ObjectivesSaveResult };
};
