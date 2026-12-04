// Ekran „Zmiany ACWP” – app/src/Modules/Runs (Models/AcwpChangesWeb.cs, Services/AcwpChangesApi.cs).

export type AcwpMode = 'runs' | 'periods';

/** AcwpQuery.cs – zakres i wybór porównania; null / brak – wartość domyślna. */
export type AcwpQuery = {
  project: string;
  kind?: string | null;
  wbsElements?: string[] | null;
  costElement?: string | null;
  pinId?: number | null;
  mode: AcwpMode;
  before?: number | null;
  after?: number | null;
  periodPin?: number | null;
  beforePeriod?: string | null;
  afterPeriod?: string | null;
  onlyChanges: boolean;
};

export type AcwpPin = { pinId: number; label: string; isPeriodClose: boolean };
export type AcwpAmount = { label: string; before: number; after: number; delta: number; percent: number | null };
export type AcwpSeries = { kind: string; amounts: number[]; averages: number[]; jumps: boolean[] };
export type AcwpChart = { source: string; periods: string[]; series: AcwpSeries[]; cumulative: number[]; note: string };
export type AcwpJump = { kind: string; period: string; amount: number; average: number };

export type AcwpOverview = {
  project: string;
  /** Brak danych (bez uruchomień) – zamiast porównania. */
  message: string | null;
  mode: AcwpMode;
  pins: AcwpPin[];
  before: number | null;
  after: number | null;
  periodPin: number | null;
  periods: string[];
  beforePeriod: string | null;
  afterPeriod: string | null;
  beforeLabel: string;
  afterLabel: string;
  total: AcwpAmount | null;
  kinds: AcwpAmount[];
  chart: AcwpChart | null;
  jumps: AcwpJump[];
  note: string;
};

export type AcwpItem = { label: string; before: number; after: number; delta: number; hasChildren: boolean };
export type AcwpLevel = { level: string; items: AcwpItem[]; rest: AcwpAmount | null; restCount: number; total: AcwpAmount };

export type AcwpLineState = 'nowa' | 'usunięta' | 'zmieniona' | 'bez zmian';
export type AcwpLine = {
  state: AcwpLineState;
  beforeAmount: number | null;
  afterAmount: number | null;
  delta: number;
  beforeQuantity: number | null;
  afterQuantity: number | null;
  wbsElement: string | null;
  costElement: string | null;
  period: string;
  createdOn: string | null;
  costElementName: string | null;
  coObjectName: string | null;
  currency: string | null;
  valueTranCurr: number | null;
  partnerObject: string | null;
  originalMaterial: string | null;
  purchaseOrder: string | null;
  invoice: string | null;
  order: string | null;
  file: string;
  row: number;
};
export type AcwpSide = { side: string; lines: number; sum: number; truncated: boolean };
export type AcwpLines = {
  title: string;
  cells: number;
  sides: AcwpSide[];
  new: number;
  removed: number;
  changed: number;
  unchanged: number;
  shown: number;
  matching: number;
  lines: AcwpLine[];
};

export type AcwpMethods = {
  /** Poziom 1 – podsumowanie: wybór porównania (domyślne uzupełnione), ACWP razem, rodzaje, wykres przyrostów, skoki. */
  'Acwp.Overview': { params: AcwpQuery; result: AcwpOverview };
  /** Poziom 2 – pozycje pod ścieżką (rodzaj → cost element → element WBS → okres); limit – pierwsze N, reszta zbiorczo. */
  'Acwp.Level': { params: { query: AcwpQuery; path: string[]; limit: number | null }; result: AcwpLevel };
  /** Poziom 3 – linie źródłowe ACTUALS pozycji (rest – pozostałe poza limitem; state – tylko linie w stanie). */
  'Acwp.Lines': { params: { query: AcwpQuery; path: string[]; rest: boolean; limit: number | null; state: AcwpLineState | null }; result: AcwpLines };
  'Acwp.Export': { params: AcwpQuery; result: { done: boolean; message: string; path: string | null } };
};
