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

/** Models/ProjectOverview.cs */
export type ProjectOverview = {
  code: string;
  name: string;
  type: string;
  typeLabel: string;
  createdAt: string;
  createdBy: string;
  lastRun: ProjectRun | null;
  statuses: ProjectStatusChip[];
  kpis: KpiGroup[];
  structure: ProjectStructureStats;
  hasBurdenReport: boolean;
  folders: ProjectFolders;
  readAt: string;
};

export type ProjectActionResult = { done: boolean; message: string; path: string | null };

/** Zakładki ekranu programu WPF otwierane z ekranu webowego (ProjectsApi.ClassicTabs). */
export type ClassicTab = 'structure' | 'dictionaries' | 'configuration' | 'run';

export type ProjectsMethods = {
  'Projects.GetList': { params: void; result: ProjectListEntry[] };
  'Projects.Delete': { params: { code: string }; result: boolean };
  'Projects.GetOverview': { params: { code: string }; result: ProjectOverview };
  'Projects.ExportReport': { params: { code: string; report: 'costs' | 'casCosts' }; result: ProjectActionResult };
  'Projects.CreateFolders': { params: { code: string }; result: ProjectActionResult };
  /** Ekran programu WPF na zakładce w miejscu ekranu webowego; „← Program” – powrót. */
  'Projects.OpenClassic': { params: { code: string; tab: ClassicTab }; result: boolean };
  /** Kreator programu (WPF). */
  'Projects.New': { params: void; result: boolean };
};

export type ProjectsEvents = {
  'Projects.RunFinished': { code: string };
};
