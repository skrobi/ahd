// Programy (lista) – app/src/Modules/Projects (Models/ProjectListEntry.cs, ProjectRunView.cs, Services/ProjectListApi.cs).

export type ProjectRun = {
  label: string;
  status: string;
  startedAt: string;
  finishedAt: string | null;
  errors: number;
  warnings: number;
  summary: string | null;
  running: boolean;
};

export type ProjectListEntry = { code: string; name: string; type: string; typeLabel: string; folder: string; lastRun: ProjectRun | null };

/** Models/KpiTile.cs */
export type KpiTile = { label: string; value: string; hint: string; pending: boolean };
export type KpiGroup = { name: string; tiles: KpiTile[] };
export type ProjectStatusChip = { key: string; text: string; details: string; tone: 'neutral' | 'warning' | 'error' };
export type ProjectStructureStats = { wps: number; cams: number; elementsWithoutWp: number; wpsWithoutBudget: number; start: string | null; finish: string | null };
export type ProjectFolders = { path: string; preview: string; checkLevel: 'ok' | 'warning' | 'error'; checkMessage: string; itRequest: string };

/** Models/ProjectIndicatorsView.cs – wskaźniki zapisane po zakończonym przebiegu (RUN_Indicators); note – np. nowszy przebieg jeszcze trwa. */
export type ProjectIndicators = {
  pinId: number;
  runLabel: string;
  runStatus: string;
  dataAt: string;
  savedAt: string;
  savedBy: string;
  statuses: ProjectStatusChip[];
  kpis: KpiGroup[];
  structure: ProjectStructureStats;
  note: string | null;
};

/** Models/ProjectOverview.cs – bez budowy struktury programu; indicators null – program bez zakończonego przebiegu. */
export type ProjectOverview = {
  code: string;
  name: string;
  type: string;
  typeLabel: string;
  createdAt: string;
  createdBy: string;
  lastRun: ProjectRun | null;
  /** Etap najnowszego uruchomienia prostymi słowami (jak asystent zakładki Przebieg). */
  stage: string | null;
  indicators: ProjectIndicators | null;
  hasBurdenReport: boolean;
  folders: ProjectFolders;
  readAt: string;
};

export type ProjectActionResult = { done: boolean; message: string; path: string | null };

export type ProjectsMethods = {
  'Projects.GetList': { params: void; result: ProjectListEntry[] };
  'Projects.Delete': { params: { code: string }; result: boolean };
  /** Przegląd programu: przebieg, jego etap i zapisane wskaźniki – bez budowy struktury (refresh – bez znaczenia, zostaje dla zgodności). */
  'Projects.GetOverview': { params: { code: string; refresh?: boolean }; result: ProjectOverview };
  'Projects.ExportReport': { params: { code: string; report: 'costs' | 'casCosts' }; result: ProjectActionResult };
  'Projects.CreateFolders': { params: { code: string }; result: ProjectActionResult };
};

export type ProjectsEvents = {
  'Projects.RunFinished': { code: string };
  /** Wskaźniki programu zapisane po zakończonym przebiegu (liczone w tle po Projects.RunFinished). */
  'Projects.IndicatorsSaved': { code: string };
};
