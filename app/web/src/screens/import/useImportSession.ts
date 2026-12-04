import { useCallback, useEffect, useMemo, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { ImportBatch, ImportCheck, ImportCompletedEvent, ImportLocation } from '../../bridge/contracts/import';
import { useBridgeEvent } from '../../bridge/hooks';
import { BridgeError } from '../../bridge/types';
import { useNotify } from '../../ui/components';
import { fileStage, finalStages } from './importStatus';

export type LiveFile = { location: string; fileName: string; status: string };
export type ImportFileRef = { location: string; fileName: string };

export type ImportSession = {
  loaded: boolean;
  loadError: string | null;
  locations: ImportLocation[];
  runningElsewhere: string | null;
  /** Operacja tego ekranu: „sprawdzanie źródeł” / „import”; null – brak. */
  busy: string | null;
  batchId: number | null;
  startedAt: string | null;
  message: string;
  check: ImportCheck | null;
  /** Ostatni import z historii (kiedy był); null – brak importów. */
  lastBatch: ImportBatch | null;
  /** Statusy plików z bieżącego / ostatniego importu (klucz: lokalizacja/plik). */
  live: Map<string, LiveFile>;
  result: ImportCompletedEvent | null;
  failure: string | null;
  /** Zmienia się po każdym zakończonym imporcie – historia odświeża listę. */
  historyVersion: number;
  progress: { done: number; total: number };
  /** Wymuszony import jednego pliku (Import.RunFile); null – pełny import albo brak. */
  forced: ImportFileRef | null;
  checkSources: () => Promise<void>;
  runImport: () => Promise<void>;
  /** „Pobierz” przy pliku sprawdzenia: tylko ten plik, także bez zmian od ostatniego importu. */
  runFile: (file: ImportFileRef) => Promise<void>;
  cancel: () => Promise<void>;
  reload: () => void;
};

const key = (location: string, fileName: string) => `${location}/${fileName}`;

/**
 * Stan ekranu Import wspólny dla jego widoków: stan z C# (Import.GetState – także trwający import po powrocie na
 * ekran), zdarzenia Import.Progress / Checked / Completed / Error, akcje „Sprawdź źródła”, „Importuj”, „Anuluj”.
 */
export function useImportSession(): ImportSession {
  const { notify, notifyError } = useNotify();
  const [loaded, setLoaded] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [locations, setLocations] = useState<ImportLocation[]>([]);
  const [runningElsewhere, setRunningElsewhere] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [batchId, setBatchId] = useState<number | null>(null);
  const [startedAt, setStartedAt] = useState<string | null>(null);
  const [message, setMessage] = useState('');
  const [check, setCheck] = useState<ImportCheck | null>(null);
  const [lastBatch, setLastBatch] = useState<ImportBatch | null>(null);
  const [live, setLive] = useState<Map<string, LiveFile>>(new Map());
  const [result, setResult] = useState<ImportCompletedEvent | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [forced, setForced] = useState<ImportFileRef | null>(null);
  const [historyVersion, setHistoryVersion] = useState(0);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    bridge()
      .call('Import.GetState')
      .then((state) => {
        if (!active) return;
        setLocations(state.locations);
        setRunningElsewhere(state.runningElsewhere);
        setBusy(state.busy);
        if (state.lastCheck) setCheck(state.lastCheck);
        setLastBatch(state.lastBatch);
        if (state.run) {
          setBatchId(state.run.batchId);
          setStartedAt(state.run.startedAt);
          setMessage(state.run.message);
          setLive(new Map(state.run.files.map((f) => [key(f.location, f.fileName), f])));
        }
        setLoadError(null);
        setLoaded(true);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setLoadError(error instanceof Error ? error.message : String(error));
        setLoaded(true);
      });
    return () => {
      active = false;
    };
  }, [version]);

  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useBridgeEvent('Import.Progress', (p) => {
    setMessage(p.message);
    if (p.batchId) setBatchId(p.batchId);
    if (p.fileName && p.status) {
      const file = { location: p.location ?? '', fileName: p.fileName, status: p.status };
      setLive((map) => new Map(map).set(key(file.location, file.fileName), file));
    }
  });
  useBridgeEvent('Import.Checked', setCheck);
  const refreshState = () => setVersion((v) => v + 1);
  useBridgeEvent('Import.Completed', (r) => {
    setBusy(null);
    setResult(r);
    setMessage('');
    setHistoryVersion((v) => v + 1);
    refreshState();
    notify({
      tone: r.cancelled ? 'warning' : r.errors > 0 ? 'error' : 'ok',
      title: r.notStarted ? 'Import nie rozpoczęty' : `Import #${r.batchId} ${r.cancelled ? 'przerwany' : 'zakończony'}`,
      message: r.notStarted ?? `${r.imported} zaimportowane, ${r.errors} z błędem`,
    });
  });
  useBridgeEvent('Import.Error', (e) => {
    setBusy(null);
    setFailure(e.message);
    setMessage('');
    setHistoryVersion((v) => v + 1);
    refreshState();
  });

  const checkSources = useCallback(async () => {
    setFailure(null);
    setBusy('sprawdzanie źródeł');
    try {
      setCheck(await bridge().call('Import.CheckSources', undefined, { timeoutMs: 10 * 60_000 }));
    } catch (error) {
      if (error instanceof BridgeError && error.code === 'SignInCancelled') setFailure(error.message);
      else notifyError('Sprawdzenie źródeł nie powiodło się', error);
    } finally {
      setBusy(null);
      setMessage('');
    }
  }, [notifyError]);

  const start = useCallback(async (file: ImportFileRef | null) => {
    setFailure(null);
    setResult(null);
    setLive(new Map());
    setBatchId(null);
    setForced(file);
    try {
      const started = file ? await bridge().call('Import.RunFile', file) : await bridge().call('Import.Run');
      setStartedAt(started.startedAt);
      setBusy('import');
    } catch (error) {
      if (error instanceof BridgeError && error.code === 'Busy') {
        setFailure(error.message);
        reload();
      } else notifyError('Import nie rozpoczęty', error);
    }
  }, [notifyError, reload]);
  const runImport = useCallback(() => start(null), [start]);
  const runFile = useCallback((file: ImportFileRef) => start(file), [start]);

  const cancel = useCallback(async () => {
    await bridge().call('Import.Cancel').catch((error) => notifyError('Anulowanie nie powiodło się', error));
  }, [notifyError]);

  const progress = useMemo(() => {
    const total = forced ? 1 : check?.files.filter((f) => fileStage(f.note) === 'toImport').length ?? 0;
    const done = [...live.values()].filter((f) => finalStages.has(fileStage(f.status)) && fileStage(f.status) !== 'skipped').length;
    return { done: Math.min(done, total), total };
  }, [check, live, forced]);

  return {
    loaded, loadError, locations, runningElsewhere, busy, batchId, startedAt, message, check, lastBatch, live, result, failure, historyVersion, progress, forced,
    checkSources, runImport, runFile, cancel, reload,
  };
}
