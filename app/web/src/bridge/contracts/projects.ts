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

export type ProjectsMethods = {
  'Projects.GetList': { params: void; result: ProjectListEntry[] };
  'Projects.Delete': { params: { code: string }; result: boolean };
  /** Ekran programu (WPF) w miejscu listy; „Wróć” – lista. */
  'Projects.Open': { params: { code: string }; result: boolean };
  /** Kreator programu (WPF). */
  'Projects.New': { params: void; result: boolean };
};

export type ProjectsEvents = {
  'Projects.RunFinished': { code: string };
};
