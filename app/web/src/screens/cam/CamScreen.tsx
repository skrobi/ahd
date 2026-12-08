import { useCallback, useEffect, useRef, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { CamTone, CamWorklist, SummaryTile } from '../../bridge/contracts/cam';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, LoadingIndicator, PageHeader, Sidebar, useNotify, type SidebarItem, type Tone } from '../../ui/components';
import { ProgressView } from './ProgressView';
import { ResultsView } from './ResultsView';
import { WorklistView } from './WorklistView';
import './cam.css';

export type CamTab = 'estimates' | 'progress' | 'results';

/** CAM wybrany ostatnio – powrót na ekran wczytuje tego CAM-a, a nie pierwszego z listy. */
let lastCam: string | null = null;

export const BADGE: Record<CamTone, Tone> = { '': 'neutral', ok: 'ok', warn: 'warning', crit: 'error', info: 'info', stale: 'stale' };

/** Kafelki podsumowania (kontekst WP, „Co trafi do Finansów”, wyniki EV): etykieta, wartość w kolorze poziomu. */
export function Tiles({ tiles, label }: { tiles: SummaryTile[]; label: string }) {
  return (
    <ul className="cam-tiles" aria-label={label}>
      {tiles.map((t) => (
        <li key={t.label} className="cam-tile">
          <span className="cam-tile__label">{t.label}</span>
          <strong className={`cam-tone-${t.tone || 'none'}`}>{t.value}</strong>
        </li>
      ))}
    </ul>
  );
}

/**
 * CAM (F11) – ekran webowy modułu Cam (dotąd ekran WPF): estymacje WP dla Finansów (#/cam – lista zadań cyklu, formularz WP w oknie),
 * postęp estymacji wszystkich programów (#/cam/progress), wyniki EV WP CAM-a (#/cam/results). Wersja testowa – wybór CAM-a z listy.
 * Dane i zapis – Cam.* (CamService: walidacja, blokada po wysłaniu, historia; teksty i wyliczenia – CamScreen, wspólne z ekranem WPF).
 */
export function CamScreen({ tab }: { tab: CamTab }) {
  const { notifyError } = useNotify();
  const start = useBridgeQuery('Cam.Get');
  const [cam, setCam] = useState<string | null>(lastCam);
  const [list, setList] = useState<CamWorklist | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const cams = start.data?.cams ?? [];
  const current = (cam && cams.some((c) => c.code === cam) ? cam : cams[0]?.code) ?? null;
  // Numer ostatniego wczytania – odpowiedź wcześniej wybranego CAM-a, która przyjdzie później, nie nadpisuje listy.
  const request = useRef(0);

  /** WP CAM-a ze struktur programów i lista zadań cyklu; refresh – koszty i produkcja programów od nowa („Odśwież”). */
  const load = useCallback(async (code: string, refresh = false) => {
    const no = ++request.current;
    setLoading(true);
    setError(null);
    try {
      const result = await bridge().call('Cam.Load', { cam: code, refresh }, { timeoutMs: 600_000 });
      if (no === request.current) setList(result);
    } catch (e) {
      if (no !== request.current) return;
      setList(null);
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      if (no === request.current) setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (current && list?.cam !== current) void load(current);
  }, [current]);

  /** Lista zadań od nowa – tylko estymacje cyklu (po zamknięciu formularza). */
  const refreshList = async () => {
    if (!current) return;
    try {
      setList(await bridge().call('Cam.Worklist', { cam: current }));
    } catch (e) {
      notifyError('Nie udało się odświeżyć listy', e);
      if ((e as { code?: string }).code === 'Stale') void load(current);
    }
  };

  const items: SidebarItem[] = [
    { key: 'estimates', label: 'Estymacje', to: '/cam', icon: 'file' },
    { key: 'progress', label: 'Postęp estymacji', to: '/cam/progress', icon: 'activity' },
    { key: 'results', label: 'Wyniki EV', to: '/cam/results', icon: 'pulse' },
  ];
  const label = cams.find((c) => c.code === current)?.label ?? current ?? '';

  return (
    <div className="ui-page cam">
      <PageHeader title="CAM" subtitle="Estymacje WP dla Finansów, zatwierdzanie przez analityka, wyniki EV WP przypisanych do CAM-a" />
      {start.error && (
        <Alert tone="error" title="Nie udało się wczytać CAM-ów" action={<Button onClick={start.reload}>Ponów</Button>}>
          {start.error.message}
        </Alert>
      )}
      {!start.data && start.loading && <LoadingIndicator label="Wczytywanie CAM-ów…" />}
      {start.data && (
        <>
          <div className="cam-bar">
            <label className="cam-field" title="Wersja testowa – wybór CAM-a z listy; później CAM z uprawnień zalogowanego użytkownika">
              <span>CAM</span>
              <select className="ui-input" value={current ?? ''} disabled={cams.length === 0} onChange={(e) => setCam((lastCam = e.target.value))}>
                {cams.map((c) => <option key={c.code} value={c.code}>{c.label}</option>)}
              </select>
            </label>
            <Button icon="refresh" variant="ghost" size="sm" disabled={!current || loading} onClick={() => current && void load(current, true)}
              title="Koszty ACTUALS i produkcja programów od nowa">Odśwież</Button>
            <span className="cam-cycle">{list?.cycleText ?? start.data.cycleText}</span>
          </div>
          {start.data.message && <Alert tone="info">{start.data.message}</Alert>}
          {list?.status && <Alert tone="warning">{list.status}</Alert>}
          {error && (
            <Alert tone="error" title="Nie udało się wczytać WP" action={current ? <Button onClick={() => void load(current)}>Ponów</Button> : undefined}>
              {error}
            </Alert>
          )}
          <Sidebar items={items} active={tab} label="Widoki CAM" horizontal />
          {tab !== 'progress' && loading && <LoadingIndicator label={`Wczytywanie WP – ${label} (struktury programów)…`} />}
          {tab === 'estimates' && list && !loading && <WorklistView list={list} onChanged={() => void refreshList()} />}
          {tab === 'progress' && start.data.available && <ProgressView />}
          {tab === 'results' && list && !loading && <ResultsView cam={list.cam} canUseProgramCurrency={list.canUseProgramCurrency} />}
        </>
      )}
    </div>
  );
}
