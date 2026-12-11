// Tabela struktury programu – app/src/Modules/Projects (Models/StructureRow.cs, StructureView.cs, Services/StructureApi.cs).
import type { PoNode } from './objectives';
import type { ProjectActionResult } from './projects';

/** StructureRow.cs (z wartościami wyliczanymi: AcwpOther, EacHours, Spi, Cpi, …). */
export type StructureCamLine = { label: string; year: number; value: number };
export type StructureCamEvent = { when: string; by: string; status: string; summary: string; comment: string };
/** Estymacja części WP jednego CAM-a: wartości lat, kto i kiedy wysłał / ocenił, historia. */
export type StructureCamPart = {
  cam: string;
  part: string | null;
  status: string;
  currency: string | null;
  lines: StructureCamLine[];
  finish: string;
  submitted: string;
  reviewed: string;
  note: string;
  history: StructureCamEvent[];
};
export type StructureCamView = { wp: string; name: string; cycle: string; state: string; entered: string | null; parts: StructureCamPart[] };

export type StructureRow = {
  id: string;
  parentId: string | null;
  depth: number;
  /** 'task' – wiersz zadania (Task) tworzony na ekranie z wersji roboczej (model.ts), C# go nie zwraca. */
  kind: 'objective' | 'p1s' | 'task';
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
  /** Ile części WP (CAM-ów) ma zapisaną estymację w cyklu, np. „1/3”; null – WP bez estymacji CAM. */
  camEntered?: string | null;
  /** Klucz WP w słowniku „WP i CAM”: kod P1S, a węzeł bez kodu – numer wirtualny V-NodeId; null – węzeł niezapisany. */
  wpKey: string | null;
  /** WP przodka (jeden WP na ścieżce drzewa) – pod nim nie zaznacza się WP. */
  inheritedWp: string | null;
  /** Nazwa przodka z tym samym kodem P1S – kod to jeden WP, zaznaczany w najwyższym wierszu z kodem; ten wiersz go nie ma. */
  sameCodeAs: string | null;
  [column: string]: unknown;
};

export type StructureGridRow = { row: StructureRow; editable: string[] };
export type StructureEditorKind = 'text' | 'date' | 'number' | 'check' | 'cam' | 'category' | 'mpk';
export type StructureColumn = { key: string; header: string; group: string; description: string; width: number; mono: boolean; right: boolean; editor: StructureEditorKind | null };
export type StructureGroup = { name: string; collapsed: boolean; description: string };
export type LookupOption = { value: string; label: string };

/** NewElementCandidate.cs – element PSP z ACTUALS spoza nakładki, pod najgłębszym pasującym węzłem. */
export type NewElementCandidate = { wbsElement: string; parentKey: number; parentName: string; acwp: number; hours: number; name?: string | null };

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
  candidates: NewElementCandidate[];
};

/** StructureFileRequests.cs. */
export type StructureFileSummary = {
  done: boolean;
  message: string;
  token: string | null;
  fileName: string | null;
  fileRows: number;
  rows: number;
  newWps: number;
  cams: number;
  categories: number;
  budgets: number;
  problems: string[];
};
export type ObjectivesFileResult = { done: boolean; message: string; nodes: PoNode[] | null; added: number };

export type StructureEditResult = { id: string; saved: boolean; message: string };

export type StructureMethods = {
  'Projects.GetStructure': { params: { code: string; refresh?: boolean }; result: StructureView };
  'Projects.SaveStructureCells': {
    params: { code: string; edits: Array<{ rowId: string; changes: Record<string, string | null> }> };
    result: { results: StructureEditResult[]; view: StructureView };
  };
  /** Okno zapisu pliku otwiera C# (frontend nie dotyka systemu plików). */
  'Projects.ExportStructure': { params: { code: string }; result: ProjectActionResult };
  /** Krok 1: C# otwiera okno wyboru pliku i czyta strukturę (WP/CAM/kategoria/budżet) – podsumowanie z tokenem. */
  'Projects.ReadStructureFile': { params: { code: string }; result: StructureFileSummary };
  /** Krok 2: zapis wczytanego pliku (token z kroku 1). */
  'Projects.ApplyStructureFile': {
    params: { code: string; token: string };
    result: { results: StructureEditResult[]; view: StructureView };
  };
  /** Excel Performance Objectives do szkicu nakładki: add – dołóż nowe, replace – podmień (zachowuje węzły wg PSP). */
  'Projects.ReadObjectivesFile': { params: { code: string; mode: 'add' | 'replace'; nodes: PoNode[] }; result: ObjectivesFileResult };
  /** Import źródeł (logowanie i pobranie ACTUALS / P1S) – okno logowania otwiera C#. */
  'Projects.ImportSources': { params: { code: string }; result: ProjectActionResult };
  /** Zakres ekranu „Zmiany ACWP” z komórki wiersza (kolumny Acwp, AcwpLabor, AcwpMaterial, AcwpOther): rodzaj, elementy WBS z poddrzewem. */
  'Projects.CamEstimates': { params: { code: string; rowId: string }; result: StructureCamView };
  'Projects.AcwpScope': { params: { code: string; rowId: string; column: string }; result: { kind: string | null; wbsElements: string[] | null; scope: string } };
};
