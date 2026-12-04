// Import RABIT – app/src/Modules/Import (Models/Import*.cs, Services/ImportApi.cs; wiersze historii – Shared/Models/Db).

export type ImportLocation = { name: string; path: string; isManualFolder: boolean; configuredPath: string };
export type LocationCheck = { name: string; configuredPath: string; path: string; accessible: boolean; status: string };
export type ImportFile = { location: string; fileName: string; size: number; modified: string; recognition: string; note: string; matches: boolean };
export type ImportCheck = { locations: LocationCheck[]; files: ImportFile[]; checkedAt: string };
export type ImportIssue = { level: 'error' | 'warning' | 'ok'; message: string; element: string | null };
export type ImportFileStatus = { location: string; fileName: string; status: string };
export type ImportRunSnapshot = { batchId: number | null; startedAt: string; message: string; files: ImportFileStatus[] };

export type ImportState = {
  locations: ImportLocation[];
  /** Import innej osoby: kto i od kiedy; null – nikt. */
  runningElsewhere: string | null;
  /** Operacja tego ekranu: „sprawdzanie źródeł” albo „import”; null – brak. */
  busy: string | null;
  run: ImportRunSnapshot | null;
  /** Pliki pasujące do maski definicji (pozostałych ekran nie pokazuje). */
  lastCheck: ImportCheck | null;
  /** Ostatni import z historii; null – brak importów. */
  lastBatch: ImportBatch | null;
};

/** ImportBatchRow.cs */
export type ImportBatch = {
  id: number;
  startedAt: string;
  finishedAt: string | null;
  user: string;
  machine: string;
  appVersion: string;
  files: number;
  imported: number;
  skipped: number;
  duplicates: number;
  unrecognized: number;
  errors: number;
  status: string;
};

/** SourceFileSeenRow.cs */
export type ImportSeenFile = {
  id: number;
  batchId: number;
  location: string;
  fileName: string;
  size: number;
  modifiedAt: string;
  sha256: string | null;
  decision: string;
  sourceCode: string | null;
  rows: number | null;
  description: string;
};

/** SourceFileRow.cs – zapisana wersja pliku (Import.GetLatestFiles: najnowsza na lokalizację i nazwę pliku). */
export type ImportStoredFile = {
  id: number;
  location: string;
  fileName: string;
  sourceCode: string;
  size: number;
  modifiedAt: string;
  rowCount: number;
  batchId: number;
  importedAt: string;
  importedBy: string;
  canonicalStatus: string;
  canonicalRows: number;
};

export type ImportBatchDetails = { batch: ImportBatch | null; files: ImportSeenFile[]; problems: ImportIssue[] };

export type ImportProgressEvent = { message: string; batchId: number | null; location: string | null; fileName: string | null; status: string | null; at: string };
export type ImportCompletedEvent = {
  batchId: number;
  cancelled: boolean;
  notStarted: string | null;
  summary: string;
  files: number;
  imported: number;
  skipped: number;
  duplicates: number;
  unrecognized: number;
  errors: number;
  issues: ImportIssue[];
};

export type ImportMethods = {
  'Import.GetState': { params: void; result: ImportState };
  'Import.GetHistory': { params: { count: number }; result: ImportBatch[] };
  'Import.GetBatchDetails': { params: { batchId: number }; result: ImportBatchDetails };
  'Import.CheckSources': { params: void; result: ImportCheck };
  'Import.Run': { params: void; result: { startedAt: string } };
  /** Wymuszony import jednego pliku ze sprawdzenia (także bez zmian od ostatniego importu) – ImportService.RunFile. */
  'Import.RunFile': { params: { location: string; fileName: string }; result: { startedAt: string } };
  'Import.Cancel': { params: void; result: boolean };
  /** Ostatnie dane w bazie: najnowsza wersja każdego pliku, od ostatnio zaimportowanej. */
  'Import.GetLatestFiles': { params: { count: number }; result: ImportStoredFile[] };
  /** „Usuń” – wersja pliku z danymi (ImportService.DeleteFile); plik wraca przy kolejnym imporcie. */
  'Import.DeleteFile': { params: { fileId: number }; result: { deleted: boolean; message: string } };
};

export type ImportEvents = {
  'Import.Progress': ImportProgressEvent;
  'Import.Checked': ImportCheck;
  'Import.Completed': ImportCompletedEvent;
  'Import.Error': { message: string };
};
