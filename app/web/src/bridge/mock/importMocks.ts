import type {
  ImportBatch,
  ImportBatchDetails,
  ImportStoredFile,
  ImportCheck,
  ImportFile,
  ImportLocation,
  ImportSeenFile,
  ImportState,
} from '../contracts/import';
import { delay, MockError, type MockHandler } from './mockTransport';

// Dane testowe Importu RABIT – nazwy plików i lokalizacji jak w PZL; czasy liczone od „teraz”.
const now = () => new Date().toISOString();
const hoursAgo = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();

const locations: ImportLocation[] = [
  { name: 'Koszty CES', path: '\\\\pzlsp.intl.lmco.com@SSL\\DavWWWRoot\\sites\\RABIT\\CES', isManualFolder: false, configuredPath: 'https://pzlsp.intl.lmco.com/sites/RABIT/CES' },
  { name: 'Struktura P1S', path: '\\\\pzlsp.intl.lmco.com@SSL\\DavWWWRoot\\sites\\RABIT\\P1S', isManualFolder: false, configuredPath: 'https://pzlsp.intl.lmco.com/sites/RABIT/P1S' },
  { name: 'Do_importu', path: '\\\\serwer\\udzial\\PZL-EV-TEST\\00_Global\\RABIT\\Do_importu', isManualFolder: true, configuredPath: '\\\\serwer\\udzial\\PZL-EV-TEST\\00_Global\\RABIT\\Do_importu' },
];

type Template = { location: string; file: string; recognition: string; matches: boolean; size: number; rows: number | null; outcome: 'imported' | 'skipped' | 'unrecognized' | 'error'; error?: string };
const templates: Template[] = [
  { location: 'Koszty CES', file: 'ACTUALS_M28_2026-11.xlsx', recognition: 'ACTUALS', matches: true, size: 68_400_000, rows: 412_905, outcome: 'imported' },
  { location: 'Koszty CES', file: 'ACTUALS_S70_2026-11.xlsx', recognition: 'ACTUALS', matches: true, size: 41_200_000, rows: 251_377, outcome: 'imported' },
  { location: 'Koszty CES', file: 'ACTUALS_BH_2026-11.csv', recognition: 'ACTUALS', matches: true, size: 9_830_000, rows: 61_044, outcome: 'skipped' },
  { location: 'Koszty CES', file: 'CES_COSTS_M28.xlsx', recognition: 'CES_COSTS', matches: true, size: 3_120_000, rows: 18_220, outcome: 'imported' },
  { location: 'Koszty CES', file: 'CES_COSTS_S70.csv', recognition: 'CES_COSTS', matches: true, size: 2_410_000, rows: null, outcome: 'error', error: '14 wierszy z datą księgowania spoza okresu 2026-11 – plik nie został zapisany' },
  { location: 'Koszty CES', file: 'RABIT_export_0112.xlsx', recognition: '', matches: false, size: 512_000, rows: null, outcome: 'unrecognized' },
  { location: 'Struktura P1S', file: 'P1S_STRUCT_M28.xlsx', recognition: 'P1S_STRUCT', matches: true, size: 7_700_000, rows: 38_412, outcome: 'skipped' },
  { location: 'Struktura P1S', file: 'P1S_STRUCT_S70.xlsx', recognition: 'P1S_STRUCT', matches: true, size: 5_100_000, rows: 26_980, outcome: 'imported' },
  { location: 'Struktura P1S', file: 'P1S_STRUCT_BH.xlsx', recognition: 'P1S_STRUCT', matches: true, size: 1_900_000, rows: 9_114, outcome: 'skipped' },
  { location: 'Struktura P1S', file: '~$P1S_STRUCT_M28.xlsx', recognition: '', matches: false, size: 165, rows: null, outcome: 'unrecognized' },
  { location: 'Do_importu', file: 'ACTUALS_M28_2026-10_korekta.xlsx', recognition: 'ACTUALS', matches: true, size: 1_240_000, rows: 7_402, outcome: 'imported' },
  { location: 'Do_importu', file: 'PROGRESS_M28_T48.xlsx', recognition: 'PROGRESS', matches: true, size: 880_000, rows: 3_311, outcome: 'imported' },
  { location: 'Do_importu', file: 'notatki_finanse.docx', recognition: '', matches: false, size: 48_000, rows: null, outcome: 'unrecognized' },
];

const users = [['PZL\\anowak', 'PZL-NB-1142'], ['PZL\\jkowalski', 'PZL-PC-0871'], ['PZL\\pwisniewska', 'PZL-NB-1307']] as const;

function decisionOf(t: Template) {
  return t.outcome === 'imported' ? 'zaimportowany' : t.outcome === 'skipped' ? 'pominięty' : t.outcome === 'unrecognized' ? 'nierozpoznany' : 'błąd';
}
function descriptionOf(t: Template) {
  if (t.outcome === 'imported') return `${t.rows?.toLocaleString('pl-PL')} wierszy, sumy zgodne z plikiem`;
  if (t.outcome === 'skipped') return 'bez zmian od ostatniego importu (nazwa, rozmiar i data zmiany)';
  if (t.outcome === 'unrecognized') return 'nazwa nie pasuje do żadnej aktywnej definicji źródła';
  return t.error ?? 'błąd';
}

// Historia: import #87 – najnowszy (z błędem), wcześniejsze co ok. 20 h.
let history: ImportBatch[] = Array.from({ length: 42 }, (_, i) => {
  const id = 87 - i;
  const [user, machine] = users[i % users.length]!;
  const started = hoursAgo(2 + i * 19.5);
  const kind = i === 0 ? 'errors' : i % 13 === 5 ? 'cancelled' : i % 7 === 3 ? 'errors' : 'ok';
  const files = 11 + (i % 3);
  const errors = kind === 'errors' ? 1 + (i % 2) : 0;
  const imported = kind === 'cancelled' ? 2 : 3 + (i % 4);
  return {
    id,
    startedAt: started,
    finishedAt: new Date(Date.parse(started) + (95 + (i * 37) % 400) * 1000).toISOString(),
    user,
    machine,
    appVersion: i < 10 ? '0.60.0' : '0.59.2',
    files,
    imported,
    skipped: kind === 'cancelled' ? 0 : files - imported - errors - 3,
    duplicates: i % 5 === 0 ? 1 : 0,
    unrecognized: 3,
    errors,
    status: kind === 'errors' ? 'zakończony z błędami' : kind === 'cancelled' ? 'przerwany' : 'zakończony',
  };
});

function seenFor(batch: ImportBatch): ImportSeenFile[] {
  return templates.map((t, i) => {
    const errorHere = t.outcome === 'error' && batch.errors > 0;
    const outcome = t.outcome === 'error' && !errorHere ? 'imported' : t.outcome;
    const tt = { ...t, outcome } as Template;
    return {
      id: batch.id * 100 + i,
      batchId: batch.id,
      location: t.location,
      fileName: t.file,
      size: t.size,
      modifiedAt: new Date(Date.parse(batch.startedAt) - (i + 1) * 3_100_000).toISOString(),
      sha256: t.matches ? `${(batch.id * 7919 + i).toString(16)}e3b0c44298fc1c149afbf4c8996fb924` : null,
      decision: decisionOf(tt),
      sourceCode: t.recognition || null,
      rows: outcome === 'imported' || outcome === 'skipped' ? t.rows : null,
      description: descriptionOf(tt),
    };
  });
}

let lastCheck: ImportCheck | null = null;
let busy: string | null = null;
let run: { batchId: number | null; startedAt: string; message: string; files: Map<string, { location: string; fileName: string; status: string }>; controller: AbortController } | null = null;

function check(): ImportCheck {
  const files: ImportFile[] = templates.filter((t) => t.matches).map((t, i) => ({
    location: t.location,
    fileName: t.file,
    size: t.size,
    modified: hoursAgo(1 + i * 0.7),
    recognition: t.recognition,
    note: !t.matches ? 'nierozpoznany – nazwa nie pasuje do żadnej definicji' : t.outcome === 'skipped' ? 'zostanie pominięty – bez zmian od ostatniego importu' : 'zostanie zaimportowany',
    matches: t.matches,
  }));
  return {
    checkedAt: now(),
    locations: locations.map((l) => ({
      name: l.name,
      configuredPath: l.configuredPath,
      path: l.path,
      accessible: true,
      status: `dostęp OK (${l.isManualFolder ? 'folder' : 'HTTPS'}): plików ${templates.filter((t) => t.location === l.name).length}, pasujących do definicji ${templates.filter((t) => t.location === l.name && t.matches).length}`,
    })),
    files,
  };
}

/** Ostatnie dane w bazie – najnowsza wersja każdego pobranego pliku wzorca. */
let stored: ImportStoredFile[] = templates
  .filter((t) => t.outcome === 'imported')
  .map((t, i) => ({
    id: 900 + i, location: t.location, fileName: t.file, sourceCode: t.recognition, size: t.size, modifiedAt: hoursAgo(30 + i),
    rowCount: t.rows ?? 0, batchId: 42, importedAt: hoursAgo(2 + i * 5), importedBy: users[i % users.length]![0], canonicalStatus: 'utworzone', canonicalRows: t.rows ?? 0,
  }));

export const importMocks: Record<string, MockHandler> = {
  'Import.GetState': (): ImportState => ({
    locations,
    runningElsewhere: null,
    busy,
    run: run && { batchId: run.batchId, startedAt: run.startedAt, message: run.message, files: [...run.files.values()] },
    lastCheck,
    lastBatch: history[0] ?? null,
  }),
  'Import.GetHistory': (params) => history.slice(0, (params as { count: number }).count),
  'Import.GetBatchDetails': (params): ImportBatchDetails => {
    const { batchId } = params as { batchId: number };
    const batch = history.find((b) => b.id === batchId) ?? null;
    if (!batch) return { batch: null, files: [], problems: [] };
    const files = seenFor(batch).filter((f) => f.decision !== 'nierozpoznany');
    const problems = files
      .filter((f) => f.decision === 'błąd')
      .map((f) => ({ level: 'error' as const, message: `${f.fileName}: ${f.description}`, element: f.location }));
    if (batch.id % 4 === 0) problems.push({ level: 'error', message: 'Lokalizacja niedostępna: IOException: The network path was not found', element: 'Struktura P1S' } as never);
    return { batch, files, problems };
  },
  'Import.CheckSources': async (_params, emit, signal) => {
    if (busy) throw new MockError('Busy', `Trwa ${busy} – poczekaj na zakończenie.`);
    busy = 'sprawdzanie źródeł';
    try {
      emit('Import.Progress', { message: 'Logowanie do SharePoint (pzlsp.intl.lmco.com)…', batchId: null, location: null, fileName: null, status: null, at: now() });
      await delay(900, signal);
      lastCheck = check();
      return lastCheck;
    } finally {
      busy = null;
    }
  },
  'Import.Run': (_params, emit) => startRun(emit, null),
  // Wymuszony import jednego pliku – także „bez zmian” (outcome skipped → zaimportowany).
  'Import.RunFile': (params, emit) => startRun(emit, params as { location: string; fileName: string }),
  'Import.GetLatestFiles': (params) => stored.slice(0, (params as { count: number }).count),
  'Import.DeleteFile': (params) => {
    const { fileId } = params as { fileId: number };
    if (busy) return { deleted: false, message: `Nie usunięto – trwa ${busy}.` };
    if (!stored.some((f) => f.id === fileId)) return { deleted: false, message: 'Nie usunięto – tej wersji pliku nie ma już w bazie.' };
    stored = stored.filter((f) => f.id !== fileId);
    return { deleted: true, message: 'Usunięto dane pliku – wróci przy kolejnym imporcie.' };
  },
  'Import.Cancel': () => {
    if (!run) return false;
    run.controller.abort();
    return true;
  },
};

/** Import w tle (Import.Run, Import.RunFile): postęp plików i wynik zdarzeniami; only – jeden plik. */
function startRun(emit: Parameters<MockHandler>[1], only: { location: string; fileName: string } | null) {
  if (busy) throw new MockError('Busy', `Trwa ${busy} – poczekaj na zakończenie.`);
  busy = 'import';
  const controller = new AbortController();
  run = { batchId: null, startedAt: now(), message: 'Logowanie do SharePoint…', files: new Map(), controller };
  const current = run;
  const progress = (message: string, extra: { batchId?: number; location?: string; fileName?: string; status?: string } = {}) => {
    current.message = message;
    if (extra.batchId) current.batchId = extra.batchId;
    if (extra.fileName) current.files.set(`${extra.location}/${extra.fileName}`, { location: extra.location!, fileName: extra.fileName, status: extra.status! });
    emit('Import.Progress', { message, batchId: extra.batchId ?? null, location: extra.location ?? null, fileName: extra.fileName ?? null, status: extra.status ?? null, at: now() });
  };
  void (async () => {
    const batchId = (history[0]?.id ?? 0) + 1;
    const counts = { imported: 0, skipped: 0, unrecognized: 0, errors: 0 };
    let cancelled = false;
    try {
      progress('Logowanie do SharePoint (pzlsp.intl.lmco.com)…');
      await delay(700, controller.signal);
      progress('Sprawdzanie źródeł…');
      await delay(700, controller.signal);
      lastCheck = check();
      emit('Import.Checked', lastCheck);
      progress(`Import #${batchId} rozpoczęty…`, { batchId });
      const chosen = templates
        .filter((x) => x.matches && (!only || (x.location === only.location && x.file === only.fileName)))
        .map((x): Template => (only && x.outcome === 'skipped' ? { ...x, outcome: 'imported', rows: x.rows ?? 5000 } : x));
      for (const [index, t] of chosen.entries()) {
        const label = `[${index + 1}] ${t.location} / ${t.file}`;
        const file = { location: t.location, fileName: t.file };
        if (t.matches && t.outcome !== 'skipped') {
          progress(`${label}: 1/4 pobieranie na dysk`, { ...file, status: `1/4 pobieranie na dysk – ${Math.round(t.size / 1_000_000)} MB` });
          await delay(450, controller.signal);
          progress(`${label}: 3/4 odczyt i zapis wierszy`, { ...file, status: `3/4 odczyt i zapis wierszy do bazy – ${Math.round((t.rows ?? 5000) / 2).toLocaleString('pl-PL')} wierszy · 4 s` });
          await delay(650, controller.signal);
        } else {
          await delay(120, controller.signal);
        }
        const tt = t;
        counts[t.outcome === 'imported' ? 'imported' : t.outcome === 'skipped' ? 'skipped' : t.outcome === 'unrecognized' ? 'unrecognized' : 'errors']++;
        progress(`${label}: ${decisionOf(tt)}`, { ...file, status: `${decisionOf(tt)} – ${descriptionOf(tt)}` });
      }
    } catch {
      cancelled = true;
      for (const f of current.files.values()) if (/^[1-4]\/4/.test(f.status)) progress('przerwany', { location: f.location, fileName: f.fileName, status: 'przerwany – plik nie zapisany' });
    }
    counts.unrecognized = only ? 0 : templates.filter((t) => !t.matches).length;
    const files = counts.imported + counts.skipped + counts.unrecognized + counts.errors;
    const status = cancelled ? 'przerwany' : counts.errors > 0 ? 'zakończony z błędami' : 'zakończony';
    history = [{ id: batchId, startedAt: current.startedAt, finishedAt: now(), user: 'PZL\\programista', machine: 'PZL-NB-DEMO', appVersion: '0.60.0', files, imported: counts.imported, skipped: counts.skipped, duplicates: 0, unrecognized: counts.unrecognized, errors: counts.errors, status }, ...history];
    busy = null;
    run = null;
    emit('Import.Completed', {
      batchId,
      cancelled,
      notStarted: null,
      summary: `Pliki: ${files} · zaimportowane ${counts.imported} · pominięte ${counts.skipped} · duplikaty 0 · nierozpoznane ${counts.unrecognized} · błędy ${counts.errors}${cancelled ? ' · PRZERWANY' : ''}`,
      files: files - counts.unrecognized,
      ...counts,
      duplicates: 0,
      issues: cancelled ? [] : [{ level: 'error', message: 'CES_COSTS_S70.csv: 14 wierszy z datą księgowania spoza okresu 2026-11 – plik nie został zapisany', element: 'Koszty CES' }],
    });
  })();
  return { startedAt: current.startedAt };
}
