// Pulpit – app/src/Modules/Dashboard (Models/Dashboard*.cs, Services/DashboardApi.cs).

export type DashboardTone = 'neutral' | 'ok' | 'info' | 'warning' | 'error';
export type DashboardPill = { tone: DashboardTone; text: string };

export type DashboardCard = {
  code: string;
  tag: string;
  subtitle: string;
  /** Moduł otwierany kliknięciem (openModule w powłoce webowej); null – karta bez przejścia. */
  moduleKey: string | null;
  tone: DashboardTone;
  pills: DashboardPill[];
};

export type DashboardProblem = { problemId: number; level: DashboardTone; source: string; text: string; at: string };
export type DashboardEvent = { at: string; where: string; who: string; message: string };

export type DashboardOverview = {
  eyebrow: string;
  cards: DashboardCard[];
  attention: DashboardProblem[];
  events: DashboardEvent[];
  readAt: string;
};

export type DashboardMethods = {
  'Dashboard.GetOverview': { params: void; result: DashboardOverview };
  'Dashboard.ResolveProblem': { params: { problemId: number }; result: boolean };
};
