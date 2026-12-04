// Zakładka Przebieg ekranu programu – app/src/Modules/Projects (Models/RunScreen.cs, Services/RunApi.cs).
import type { LookupOption } from './structure';

/** RunPinView – uruchomienie przebiegu. */
export type RunPin = {
  pinId: number;
  code: string;
  pinNo: number;
  status: string;
  startedAt: string;
  startedBy: string;
  finishedAt: string | null;
  errors: number;
  warnings: number;
  summary: string | null;
  period: string | null;
  isClosingWeek: boolean;
  isFrozen: boolean;
  frozenText: string;
  isLatest: boolean;
  /** Wynik zamknięcia okresu – porównania „od zamknięcia do zamknięcia”. */
  isPeriodClose?: boolean;
};

/** RunStepWebView – etap uruchomienia; statusy – RunStepStatuses (Shared/Models/Pipeline/RunWorkflow.cs). */
export type RunStep = {
  no: number;
  name: string;
  action: string;
  status: 'Oczekuje' | 'Do wykonania' | 'W toku' | 'Zakończony' | 'Wymaga akcji' | 'Błąd' | 'Nieaktualny' | string;
  startedAt: string | null;
  finishedAt: string | null;
  actedBy: string | null;
  errors: number;
  warnings: number;
  comment: string | null;
  canConfirm: boolean;
  canRerun: boolean;
};

/** Problem (ERROR / WARNING); change względem uruchomienia porównywanego: new – nie było, changed – inna kwota (before), same – bez zmian. */
export type RunProblem = {
  stepNo: number | null;
  check: string;
  level: 'error' | 'warning';
  element: string | null;
  message: string;
  amount: number | null;
  change?: 'new' | 'changed' | 'same' | null;
  before?: number | null;
};

/** RunCheckDiffView – kontrola: było → jest. */
export type RunCheckDiff = {
  check: string;
  level: 'error' | 'warning';
  stepNo: number | null;
  now: number;
  before: number;
  new: number;
  resolved: number;
  amountNow: number | null;
  amountBefore: number | null;
};

/** RunComparisonView – porównanie z wcześniejszym uruchomieniem (base). */
export type RunComparison = {
  base: RunPin;
  checks: RunCheckDiff[];
  resolved: RunProblem[];
  new: number;
  same: number;
  changed: number;
  resolvedCount: number;
};

export type RunScreen = {
  code: string;
  available: boolean;
  running: boolean;
  progress: string | null;
  pins: RunPin[];
  pin: RunPin | null;
  steps: RunStep[];
  problems: RunProblem[];
  canStart: boolean;
  canContinue: boolean;
  /** Liczba wszystkich problemów (lista – najwyżej 100 na kontrolę). */
  problemTotal: number;
  /** Uruchomienia do porównania: wcześniejsze i zamknięcia wcześniejszych okresów. */
  compareOptions: RunPin[] | null;
  comparison: RunComparison | null;
  /** Zestawy walutowe ACTUALS (Pole kwoty ACTUALS) – okno „Uzupełnij parametry” etapu Weryfikacja programu. */
  currencySets?: LookupOption[] | null;
};

export type RunActionResult = { started: boolean; message: string };

export type RunsMethods = {
  /** comparePinId: null – poprzednie zakończone uruchomienie, 0 – bez porównania. */
  'Projects.GetRun': { params: { code: string; pinId?: number | null; comparePinId?: number | null }; result: RunScreen };
  'Projects.StartRun': { params: { code: string }; result: RunActionResult };
  'Projects.ContinueRun': { params: { code: string; pinId: number }; result: RunActionResult };
  /** Potwierdzenie etapu z komentarzem (także akceptacja błędów). */
  'Projects.ConfirmStep': { params: { code: string; pinId: number; stepNo: number; comment: string }; result: RunActionResult };
  'Projects.RerunStep': { params: { code: string; pinId: number; stepNo: number }; result: RunActionResult };
};

export type RunsEvents = {
  'Projects.RunProgress': { code: string; text: string };
};
