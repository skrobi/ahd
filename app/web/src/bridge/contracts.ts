// Typowane kontrakty mostka: metoda → parametry i wynik, zdarzenie → treść. Odpowiadają rekordom C#
// (JSON camelCase, wyliczenia jako tekst camelCase, daty ISO 8601). Nowy moduł dopisuje swoje typy w
// osobnym pliku src/bridge/contracts/<moduł>.ts i dołącza je tutaj.
import type { AcwpMethods } from './contracts/acwp';
import type { AdministrationMethods } from './contracts/administration';
import type { AppMethods, AppEvents } from './contracts/app';
import type { CamMethods } from './contracts/cam';
import type { DashboardMethods } from './contracts/dashboard';
import type { DiagnosticsMethods } from './contracts/diagnostics';
import type { DictionariesEvents, DictionariesMethods } from './contracts/dictionaries';
import type { ImportEvents, ImportMethods } from './contracts/import';
import type { ObjectivesMethods } from './contracts/objectives';
import type { StructureMethods } from './contracts/structure';
import type { ProjectsEvents, ProjectsMethods } from './contracts/projects';
import type { RunsEvents, RunsMethods } from './contracts/runs';
import type { RunDetailsMethods } from './contracts/runDetails';
import type { RunTemplatesMethods } from './contracts/runTemplates';
import type { PreviewMethods, PreviewEvents } from './contracts/preview';
import type { WizardMethods } from './contracts/wizard';

export type ApiMethods = AcwpMethods & AdministrationMethods & AppMethods & CamMethods & DashboardMethods & DiagnosticsMethods & DictionariesMethods & ImportMethods & ProjectsMethods & ObjectivesMethods & StructureMethods & RunsMethods & RunDetailsMethods & RunTemplatesMethods & PreviewMethods & WizardMethods;
export type ApiEvents = AppEvents & DictionariesEvents & ImportEvents & ProjectsEvents & RunsEvents & PreviewEvents;

export type MethodName = keyof ApiMethods;
export type EventName = keyof ApiEvents;
export type ParamsOf<M extends MethodName> = ApiMethods[M]['params'];
export type ResultOf<M extends MethodName> = ApiMethods[M]['result'];
export type PayloadOf<E extends EventName> = ApiEvents[E];
