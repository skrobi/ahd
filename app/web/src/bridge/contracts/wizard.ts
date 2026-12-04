// Kreator programu – app/src/Modules/Projects (Models/WizardWeb.cs, Services/WizardApi.cs).
import type { ObjectivesIssue, PoNode } from './objectives';
import type { ProjectActionResult } from './projects';
import type { ObjectivesFileResult } from './structure';

export type WizardOption = { value: string; label: string; description: string | null };

export type WizardStart = {
  types: WizardOption[];
  currencySets: WizardOption[];
  runTemplates: WizardOption[];
  /** Typ programu → szablon przebiegu domyślny (null – definicja wbudowana). */
  defaultRun: Record<string, string | null>;
  mappingInfo: string;
  /** Dane z bazy niewczytane – kreator działa, kontrole mogą być niepełne. */
  problem: string | null;
};

export type WizardBasicsView = { code: string; issues: ObjectivesIssue[]; folderPreview: string };
export type WizardGlobalView = { name: string; rows: number; lastChange: string };
export type WizardDictionaryView = {
  code: string;
  name: string;
  /** Słownik wczytywany z pliku (pozostałe – wyliczane z nakładki). */
  stored: boolean;
  file: string;
  summary: string;
  rows: number;
  errors: number;
  issues: ObjectivesIssue[];
  /** „+ klucz”, „~ zmiana”, „− klucz”. */
  lines: string[];
};
export type WizardDictionariesView = { globals: WizardGlobalView[]; dictionaries: WizardDictionaryView[]; message: string | null };
export type WizardFoldersView = { preview: string; itRequest: string; checks: ObjectivesIssue[] };
export type WizardAnalyticRow = {
  depth: number;
  name: string;
  isVirtual: boolean;
  wbsElement: string | null;
  p1s: string;
  wps: string;
  cams: string;
  bacHours: number;
  bacMaterial: number;
  start: string | null;
  finish: string | null;
  gap: string | null;
};
export type WizardCamRow = { cam: string; wps: number; bacHours: number; bacMaterial: number; start: string | null; finish: string | null };
export type WizardSummaryView = { text: string; checks: ObjectivesIssue[]; rows: WizardAnalyticRow[]; byCam: WizardCamRow[]; totals: string; currency: string };
export type WizardCreateResult = { created: boolean; code: string; steps: string[]; issues: ObjectivesIssue[]; message: string };

type Tree = { code: string; nodes: readonly PoNode[] };
type Basics = { code: string; name: string; type: string };

export type WizardMethods = {
  'Wizard.Start': { params: void; result: WizardStart };
  'Wizard.CheckBasics': { params: Basics; result: WizardBasicsView };
  'Wizard.ImportObjectives': { params: Tree; result: ObjectivesFileResult };
  'Wizard.ValidateObjectives': { params: Tree; result: ObjectivesIssue[] };
  'Wizard.Dictionaries': { params: Tree; result: WizardDictionariesView };
  'Wizard.LoadDictionary': { params: Tree & { dictionary: string }; result: WizardDictionariesView };
  'Wizard.LoadWorkbook': { params: Tree; result: WizardDictionariesView };
  'Wizard.RemoveDictionary': { params: Tree & { dictionary: string }; result: WizardDictionariesView };
  'Wizard.DownloadTemplate': { params: Tree; result: ProjectActionResult };
  'Wizard.Folders': { params: { code: string }; result: WizardFoldersView };
  'Wizard.Summary': { params: Basics & { currencySet: string; nodes: readonly PoNode[] }; result: WizardSummaryView };
  'Wizard.ExportAnalytic': { params: { code: string }; result: ProjectActionResult };
  'Wizard.Create': { params: Basics & { currencySet: string; runTemplate: string | null; nodes: readonly PoNode[] }; result: WizardCreateResult };
};
