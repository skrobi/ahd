// Tabela struktury programu – app/src/Modules/Projects (Models/StructureRow.cs, StructureView.cs, Services/StructureApi.cs).
import type { PoNode } from './objectives';

/** StructureRow.cs (z wartościami wyliczanymi: AcwpOther, EacHours, Spi, Cpi, …). */
export type StructureRow = {
  id: string;
  parentId: string | null;
  depth: number;
  kind: 'objective' | 'p1s';
  nodeKey: number | null;
  isVirtual: boolean;
  name: string;
  wbsElement: string | null;
  p1s: string | null;
  note: string | null;
  isGreyed: boolean;
  wp: string | null;
  cam: string | null;
  costCategory: string | null;
  wps: string[];
  gap: string | null;
  hasChildren: boolean;
  status: string | null;
  camEstimate: string | null;
  camTone: string | null;
  [column: string]: unknown;
};

export type StructureGridRow = { row: StructureRow; editable: string[] };
export type StructureEditorKind = 'text' | 'date' | 'number' | 'check' | 'cam' | 'category' | 'mpk';
export type StructureColumn = { key: string; header: string; group: string; description: string; width: number; mono: boolean; right: boolean; editor: StructureEditorKind | null };
export type StructureGroup = { name: string; collapsed: boolean; description: string };
export type LookupOption = { value: string; label: string };

export type StructureView = {
  rows: StructureGridRow[];
  columns: StructureColumn[];
  groups: StructureGroup[];
  lookups: Record<'cam' | 'category' | 'mpk', LookupOption[]>;
  nodes: PoNode[];
  currency: string | null;
  costsError: string | null;
  mappingInfo: string;
  summary: { wps: number; cams: number; elementsWithoutWp: number; wpsWithoutBudget: number };
  readAt: string;
};

export type StructureEditResult = { id: string; saved: boolean; message: string };

export type StructureMethods = {
  'Projects.GetStructure': { params: { code: string; refresh?: boolean }; result: StructureView };
  'Projects.SaveStructureCells': {
    params: { code: string; edits: Array<{ rowId: string; changes: Record<string, string | null> }> };
    result: { results: StructureEditResult[]; view: StructureView };
  };
};
