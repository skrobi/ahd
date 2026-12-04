// Ekran Przebiegi (dotąd ekran WPF) – app/src/Modules/Runs (Models/RunTemplatesWeb.cs, Services/RunTemplatesApi.cs): szablony przebiegów
// z etapami w kafelkach i reguły walidacji w SQL z testem na programie. Zapis, historia, walidacja – RunTemplateService.
import type { ConfigSaveResult } from './administration';

export type RunSaveResult = ConfigSaveResult;

export type RunRuleView = { name: string; level: string; isActive: boolean; sql: string; resultTemplate: string; description: string; tables: string[]; error: string };
export type RunStepView = {
  name: string;
  action: string;
  warningGate: string;
  approval: boolean;
  description: string;
  condition: string;
  notify: boolean;
  rules: string[];
  fixed: boolean;
};
/** Szablon: id – identyfikator (programy wskazują szablon identyfikatorem – nazwę można zmienić); null – szablon bez zapisu. */
export type RunTemplateView = { code: string; projectType: string; isActive: boolean; description: string; programs: string[]; steps: RunStepView[]; id?: number | null };
export type RunPaletteItem = { key: string; label: string; hint: string; step: RunStepView; unique: boolean };
export type RunActionNames = { import: string; pin: string; checks: string; approval: string; approveActuals: string; approveEtc: string; reconcile: string; closePeriod: string; startEtc: string };
export type RunRuleTable = { name: string; description: string; columns: string[] };
export type RunProject = { code: string; name: string; projectType: string };

export type RunTemplatesView = {
  templates: RunTemplateView[];
  rules: RunRuleView[];
  rulesAreStarters: boolean;
  missingStarters: boolean;
  projects: RunProject[];
  projectTypes: string[];
  levels: string[];
  gates: string[];
  conditions: string[];
  ruleTables: RunRuleTable[];
  palette: RunPaletteItem[];
  newTemplateSteps: RunStepView[];
  newRuleSql: string;
  actions: RunActionNames;
};

/** Etap do zapisu (C# RunStepInput – bez Fixed: klocek predefiniowany rozpoznaje serwer; nieznane pole – błąd parametrów). */
export type RunStepInput = Omit<RunStepView, 'fixed'>;
export type RunTemplateInput = { code: string; projectType: string; isActive: boolean; description: string; steps: RunStepInput[]; id: number | null };
export type RunRuleInput = { name: string; level: string; isActive: boolean; sql: string; resultTemplate: string; description: string };
export type RunRuleTestView = { columns: string[]; rows: string[][]; descriptions: string[]; note: string; error: string | null };

export type RunTemplatesMethods = {
  'RunTemplates.Get': { params: void; result: RunTemplatesView };
  /** isNew – nazwa nie może być zajęta; zmiana – nazwa bez zmian. */
  'RunTemplates.Save': { params: { template: RunTemplateInput; isNew: boolean }; result: RunSaveResult };
  /** Szablon wybrany w programach – odmowa. */
  'RunTemplates.Delete': { params: { code: string }; result: RunSaveResult };
  'RunTemplates.CreateStarters': { params: void; result: RunSaveResult };
  /** Kontrola zapytania przy edycji: błąd (pusty – dopuszczalne) i użyte tabele. */
  'RunRules.Check': { params: RunRuleInput; result: { error: string; tables: string[] } };
  /** original – nazwa zapisanej reguły (null – nowa). */
  'RunRules.Save': { params: { original: string | null; rule: RunRuleInput }; result: RunSaveResult };
  /** Reguła zaznaczona w szablonach – odmowa. */
  'RunRules.Delete': { params: { name: string }; result: RunSaveResult };
  /** Test na ostatnim uruchomieniu programu (bez zapisu wyników). */
  'RunRules.Test': { params: { rule: RunRuleInput; project: string }; result: RunRuleTestView };
};
