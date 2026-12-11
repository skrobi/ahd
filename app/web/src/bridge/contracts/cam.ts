// Ekran CAM (dotąd ekran WPF) – app/src/Modules/Cam (Models/CamWeb.cs, Services/CamApi.cs, teksty i wyliczenia – Services/CamScreen.cs):
// estymacje WP (lista zadań cyklu, formularz w oknie), postęp estymacji wszystkich programów, wyniki EV WP CAM-a.

export type CamTone = '' | 'ok' | 'warn' | 'crit' | 'info' | 'stale';
export type SummaryTile = { label: string; value: string; tone: CamTone };

export type CamStart = { available: boolean; message: string; cams: { code: string; label: string }[]; cycleText: string };

export type CamWorkRow = {
  project: string;
  wp: string;
  status: string;
  tone: CamTone;
  name: string;
  code: string;
  missing: string;
  state: string;
  etcHours: string;
  etcMaterial: string;
  action: string;
  toDo: boolean;
  /** ETC innych kosztów (tekst, „—” – bez). */
  etcOther: string;
  /** Estymacja dzielona – rodzaje kosztu części CAM-a (null – cały WP). */
  part: string | null;
  /** ETC narzutu materiałowego (tekst, „—” – bez). */
  etcOverhead: string;
};
/** pending – programy bez produkcji i kosztów (doczytywane w tle – Cam.LoadProgram). */
export type CamWorklist = {
  cam: string; cycleText: string; progressText: string; status: string; rows: CamWorkRow[]; canUseProgramCurrency: boolean; pending: string[];
};

export type CamScope = 'all' | 'labor' | 'material';
export type CamCurrency = 'program' | 'pln' | 'usd';
export type CamResultRow = {
  program: string; wp: string; name: string; finish: string; finishShifted: boolean; complete: string; spent: string; bac: string; bcws: string; bcwp: string;
  acwp: string; cv: string; sv: string; cpi: string; cpiTone: CamTone | null; spi: string; spiTone: CamTone | null; etc: string; eac: string; ieac: string;
  vac: string; vacNegative: boolean; isTotal: boolean;
};
export type CamDeviation = { level: string; tone: CamTone; title: string; text: string };
export type CamResults = {
  scope: CamScope;
  currency: CamCurrency;
  canUseProgramCurrency: boolean;
  data: { rows: CamResultRow[]; tiles: SummaryTile[]; deviations: CamDeviation[]; note: string };
};

export type CamLine = { year: number; proposal: number | null; value: number };
export type CamYearCost = { year: number; rate: string; fallback: boolean; cost: string };
export type CamCalc = { hourCosts: CamYearCost[]; summary: SummaryTile[]; finishNote: string; finishShifted: boolean; justificationLabel: string; errors: string };

export type CamEditor = {
  project: string;
  wp: string;
  title: string;
  subtitle: string;
  status: string;
  editable: boolean;
  reviewNote: string | null;
  context: SummaryTile[];
  forecastStart: string | null;
  forecastFinish: string | null;
  actualStart: string | null;
  actualFinish: string | null;
  justification: string;
  hours: CamLine[];
  materials: CamLine[];
  hoursSource: string;
  materialSource: string;
  actualNote: string;
  history: string[];
  calc: CamCalc;
  others: CamLine[];
  otherSource: string;
  /** Estymacja dzielona – rodzaje kosztu części CAM-a (null – cały WP). */
  part: string | null;
  /** Rodzaje kosztu do edycji w tej części. */
  kinds: CamKind[];
  /** CAM główny WP – daty (harmonogram); pozostali CAM-owie – tylko swoje rodzaje kosztu. */
  main: boolean;
  /** Narzut materiałowy (rodzaj kosztu Materials Overhead) w latach i źródło propozycji. */
  overheads: CamLine[];
  overheadSource: string;
};

export type CamKind = 'hours' | 'materials' | 'overheads' | 'others';

/** Wartości formularza; invalidValues – w tabeli jest wartość, której nie da się odczytać (zapis odmówiony). */
export type CamDraft = {
  forecastStart: string | null;
  forecastFinish: string | null;
  actualStart: string | null;
  actualFinish: string | null;
  justification: string | null;
  hours: CamLine[];
  materials: CamLine[];
  invalidValues: boolean;
  others: CamLine[];
  overheads: CamLine[];
};

export type CamProgressRow = { name: string; required: number; approved: number; sent: number; atCam: number; missing: number; percent: string; tone: CamTone };
export type CamProgress = { byProgram: CamProgressRow[]; byCam: CamProgressRow[]; summary: string };

/**
 * Zadanie WP ze struktury programu (docs/performance-objectives.md, rozdz. 4.2b): parentId / parent – wiersz rodzica, onWp – rodzicem jest
 * wiersz WP; taskId / version – wersja, na której pracuje CAM.
 */
export type CamTask = {
  taskId: number; version: number; parentId: string; parent: string; onWp: boolean; name: string; weight: number; percentComplete: number;
  baselineStart: string | null; baselineFinish: string | null; actualStart: string | null; actualFinish: string | null;
};
/** Zadania WP i BAC godzin WP (podpowiedź „pozostało wg zadań”). */
export type CamTasksView = { tasks: CamTask[]; bacHours: number };
/** Postęp zadania od CAM-a – % Complete i daty rzeczywiste (version – wersja, z której zaczynano). */
export type CamTaskProgress = { taskId: number; version: number; percentComplete: number; actualStart: string | null; actualFinish: string | null };

type Wp = { cam: string; project: string; wp: string };

export type CamMethods = {
  'Cam.Get': { params: void; result: CamStart };
  /**
   * WP CAM-a ze struktur programów i lista zadań cyklu. Koszty i produkcja programu – z wcześniejszego odczytu programu (pierwszy – wolny);
   * refresh – od nowa („Odśwież”).
   */
  'Cam.Load': { params: { cam: string; refresh?: boolean }; result: CamWorklist };
  /** Lista zadań od nowa – tylko estymacje (po zamknięciu formularza). */
  /** Doczytanie produkcji i kosztów programu z listy pending – lista z jego danymi. */
  'Cam.LoadProgram': { params: { cam: string; project: string; refresh?: boolean }; result: CamWorklist };
  'Cam.Worklist': { params: { cam: string }; result: CamWorklist };
  /** currency null – domyślna (waluta programu, gdy wspólna). */
  'Cam.Results': { params: { cam: string; scope: CamScope; currency: CamCurrency | null }; result: CamResults };
  'Cam.Open': { params: Wp; result: CamEditor };
  'Cam.Calculate': { params: Wp & { draft: CamDraft }; result: CamCalc };
  'Cam.Save': { params: Wp & { draft: CamDraft; submit: boolean }; result: { ok: boolean; message: string; editor: CamEditor | null } };
  /** Zadania WP otwartego formularza (bieżące ze struktury programu). */
  'Cam.Tasks': { params: Wp; result: CamTasksView };
  /** Postęp zadań (tylko zmienione) – niezależnie od statusu estymacji; view – zadania po zapisie. */
  'Cam.SaveTasks': { params: Wp & { tasks: CamTaskProgress[] }; result: { ok: boolean; message: string; view: CamTasksView | null } };
  /** Raz na cykl; refresh – od nowa (struktury wszystkich programów). */
  'Cam.Progress': { params: { refresh: boolean }; result: CamProgress };
};
