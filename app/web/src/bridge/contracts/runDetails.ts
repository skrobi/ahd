// Szczegóły przebiegu na zakładce Przebieg (dotąd panel przebiegu WPF) – app/src/Modules/Runs (Models/RunDetailsWeb.cs,
// Services/RunDetailsApi.cs); „Popraw w aplikacji” – Projects.FixTarget (Modules/Projects/Services/ProjectDictionaryScope.cs).

export type RunLevel = 'error' | 'warning' | 'info' | 'ok';

export type RunStepInfo = { no: number; gate: string; description: string | null };
export type RunLogEntry = { at: string; user: string; message: string };
export type RunMatrixCell = { pinId: number; level: RunLevel | null; text: string };
export type RunMatrixRow = { check: string; cells: RunMatrixCell[] };
export type RunMatrixColumn = { pinId: number; label: string; detail: string };

export type RunDetails = {
  pinId: number | null;
  assigned: string;
  definition: string;
  scope: string;
  pinChanges: string | null;
  steps: RunStepInfo[];
  log: RunLogEntry[];
  matrixColumns: RunMatrixColumn[];
  matrix: RunMatrixRow[];
  canReopen: boolean;
  frozenText: string;
};

/** „Pokaż zmiany” – zakres ekranu „Zmiany ACWP”. */
export type RunChangesLink = { kind: string | null; wbsElements: string[] | null; costElement: string | null; pinId: number | null; scope: string };
/** „Popraw w aplikacji” – słownik (kolumna Slownik reguły) i filtr. */
export type RunFixLink = { dictionary: string; filter: string | null };

export type RunIssueItem = {
  id: number;
  level: 'ERROR' | 'WARNING' | 'INFO' | 'OK' | string;
  check: string;
  element: string | null;
  message: string;
  amount: number | null;
  changes: RunChangesLink | null;
  fix: RunFixLink | null;
};

export type RunCell = { title: string; issues: RunIssueItem[] };
export type RunRuleSummary = { name: string; level: RunLevel; levelText: string; problems: number };

export type RunResultRow = {
  index: number;
  level: string;
  problem: string;
  hint: string | null;
  values: string[];
  changes: RunChangesLink | null;
  fix: RunFixLink | null;
};

export type RunRule = {
  name: string;
  context: string;
  data: string;
  scope: string;
  columns: string[];
  numeric: string[];
  rows: RunResultRow[];
  commonHint: string | null;
};

export type RunLine = {
  wbsElement: string | null;
  costElement: string | null;
  period: string;
  createdOn: string | null;
  costElementName: string | null;
  name: string | null;
  partner: string | null;
  purchaseOrder: string | null;
  invoice: string | null;
  order: string | null;
  quantity: number | null;
  amount: number | null;
  fileName: string;
  rowNumber: number;
};

export type RunLines = { title: string; lines: RunLine[] };
export type RunExportResult = { done: boolean; message: string; path?: string | null };

export type RunCamItem = {
  wp: string;
  name: string;
  cam: string;
  required: boolean;
  status: string;
  tone: 'ok' | 'info' | 'crit' | 'warn';
  etcHours: number | null;
  material: number | null;
  currency: string | null;
  finish: string | null;
  submitted: string;
  reviewed: string;
  note: string;
  version: string | null;
  /** Estymacja dzielona – rodzaje kosztu części CAM-a (null – cały WP). */
  part: string | null;
  /** ETC innych kosztów (null – estymacja bez innych kosztów). */
  other: number | null;
  /** ETC narzutu materiałowego (null – estymacja bez narzutu). */
  materialOverhead: number | null;
};

export type RunCamNotification = { when: string; cam: string; email: string; result: string; tone: 'ok' | 'warn'; wps: string; message: string };
export type RunCamNotify = { title: string; canResend: boolean; rows: RunCamNotification[]; message: string };

export type RunCam = {
  cycle: string;
  summary: string;
  editable: boolean;
  required: number;
  approved: number;
  sent: number;
  atCam: number;
  missing: number;
  message: string;
  items: RunCamItem[];
  notify: RunCamNotify | null;
};

/** Wiersz lat estymacji: kind – H godziny, M materiały, V narzut materiałowy, O inne koszty. */
export type RunCamLine = { kind: 'H' | 'M' | 'V' | 'O'; label: string; year: number; proposal: number | null; value: number };
export type RunCamEvent = { when: string; by: string; status: string; summary: string; comment: string };
/** Szczegóły estymacji części WP: wiersze lat, prognoza, uzasadnienie, historia (od najnowszego); canCorrect – „Popraw i zatwierdź”. */
export type RunCamDetail = {
  wp: string;
  name: string;
  cam: string;
  part: string | null;
  status: string;
  currency: string | null;
  lines: RunCamLine[];
  forecast: string;
  justification: string;
  history: RunCamEvent[];
  canCorrect: boolean;
  version: string | null;
};
export type RunCamLineEdit = { kind: RunCamLine['kind']; year: number; value: number };

export type FixTarget = { scope: 'program' | 'global'; dictionary: string; tab: 'dictionaries' | 'configuration' | null };

type Pin = { project: string; pinId: number };
type Step = Pin & { stepNo: number | null };

export type RunDetailsMethods = {
  /** pinId null – najnowsze uruchomienie. */
  'Runs.Details': { params: { project: string; pinId?: number | null }; result: RunDetails };
  'Runs.Cell': { params: Pin & { check: string }; result: RunCell };
  'Runs.StepResults': { params: Step; result: RunRuleSummary[] };
  'Runs.Rule': { params: Step & { rule: string }; result: RunRule };
  'Runs.Lines': { params: Step & { rule: string; row: number }; result: RunLines };
  /** row – także linie ACTUALS wiersza. */
  'Runs.Export': { params: Step & { rule: string; row: number | null }; result: RunExportResult };
  'Runs.Reopen': { params: Pin & { comment: string }; result: { started: boolean; message: string } };
  'Runs.Cam': { params: Pin & { stepNo: number }; result: RunCam };
  'Runs.CamDecision': {
    params: Pin & {
      stepNo: number;
      wp: string;
      decision: 'approve' | 'return' | 'reopen' | 'correct';
      note: string | null;
      version: string | null;
      cam: string | null;
      lines?: RunCamLineEdit[] | null;
    };
    result: RunCam;
  };
  'Runs.CamResend': { params: Pin & { stepNo: number }; result: RunCam };
  'Runs.CamDetail': { params: Pin & { stepNo: number; wp: string; cam: string | null }; result: RunCamDetail };
  'Runs.CamNewRound': { params: Pin & { stepNo: number; comment: string }; result: RunCam };
  'Projects.FixTarget': { params: { dictionary: string }; result: FixTarget };
};
