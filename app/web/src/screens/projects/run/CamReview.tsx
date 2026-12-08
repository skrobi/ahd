import { useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { RunCam, RunCamDetail, RunCamItem, RunCamLineEdit } from '../../../bridge/contracts/runDetails';
import { useBridgeQuery } from '../../../bridge/hooks';
import { Alert, Button, LoadingIndicator, Modal, StatusBadge, useNotify, type Tone } from '../../../ui/components';
import { formatNumber } from '../../../ui/format';
import { CamEstimateDialog } from './CamEstimateDialog';
import { camReadiness, type CamStage } from './camReady';

// Estymacje CAM etapu „Zatwierdzenie ETC” (dotąd panel WPF): liczniki wymaganych WP, decyzje Finansów (zatwierdź / zwróć z uwagą /
// otwórz ponownie z komentarzem / popraw i zatwierdź), szczegóły estymacji z historią, nowa runda estymacji (wszystkie wysłane i zatwierdzone
// wracają do CAM-ów), powiadomienia CAM z ponowną wysyłką. Decyzje – ostatnie uruchomienie, etap czeka (Editable).

const TONE: Record<RunCamItem['tone'], Tone> = { ok: 'ok', info: 'info', crit: 'error', warn: 'warning' };
const MIN_NOTE = 10;

type Ask = { item: RunCamItem; decision: 'return' | 'reopen' } | { item: null; decision: 'round' };

/** Pozycja listy – część WP jednego CAM-a (estymacja dzielona: kilka pozycji tego samego WP). */
const rowKey = (i: RunCamItem) => `${i.wp}/${i.cam}`;

/** stage – etap, na którym przebieg czeka (podpowiedź, czy można iść dalej); bez niego – podgląd w szczegółach przebiegu. */
export function CamReview({ code, pinId, stepNo, stage }: { code: string; pinId: number; stepNo: number; stage?: CamStage }) {
  const { notifyError } = useNotify();
  const q = useBridgeQuery('Runs.Cam', { project: code, pinId, stepNo });
  const [state, setState] = useState<RunCam | null>(null);
  const [onlyRequired, setOnlyRequired] = useState(true);
  const [busy, setBusy] = useState<string | null>(null);
  const [ask, setAsk] = useState<Ask | null>(null);
  const [opened, setOpened] = useState<RunCamItem | null>(null);
  const cam = state ?? q.data ?? null;

  const act = async (key: string, call: () => Promise<RunCam>) => {
    setBusy(key);
    try {
      setState(await call());
      return true;
    } catch (error) {
      notifyError('Nie udało się', error);
      if ((error as { code?: string }).code === 'Stale') refresh();
      return false;
    } finally {
      setBusy(null);
    }
  };
  const refresh = () => {
    setState(null);
    q.reload();
  };
  const decide = (item: RunCamItem, decision: 'approve' | 'return' | 'reopen', note: string | null) =>
    act(rowKey(item), () => bridge().call('Runs.CamDecision', { project: code, pinId, stepNo, wp: item.wp, decision, note, version: item.version, cam: item.cam }));
  const correct = (detail: RunCamDetail, lines: RunCamLineEdit[], note: string) =>
    act(`${detail.wp}/${detail.cam}`, () =>
      bridge().call('Runs.CamDecision', { project: code, pinId, stepNo, wp: detail.wp, decision: 'correct', note, version: detail.version, cam: detail.cam, lines }));
  const newRound = (comment: string) =>
    act('round', () => bridge().call('Runs.CamNewRound', { project: code, pinId, stepNo, comment }, { timeoutMs: 120_000 }));

  if (!cam && q.loading) return <LoadingIndicator label="Wczytywanie estymacji CAM…" />;
  if (!cam && q.error)
    return (
      <Alert tone="error" title="Estymacje CAM niedostępne" action={<Button onClick={refresh}>Ponów</Button>}>
        {q.error.message}
      </Alert>
    );
  if (!cam) return null;
  const items = onlyRequired ? cam.items.filter((i) => i.required) : cam.items;
  const readiness = camReadiness(cam, stage);
  return (
    <div className="cam-review">
      <div className="cam-review__head">
        <h3>Estymacje CAM – cykl {cam.cycle}</h3>
        <span className="ui-grow" />
        <label className="cam-review__only">
          <input type="checkbox" checked={onlyRequired} onChange={(e) => setOnlyRequired(e.target.checked)} /> tylko wymagane
        </label>
        {cam.editable && (
          <Button size="sm" variant="ghost" busy={busy === 'round'} disabled={busy !== null} onClick={() => setAsk({ item: null, decision: 'round' })}>
            Nowa runda estymacji…
          </Button>
        )}
        <Button size="sm" variant="ghost" icon="refresh" onClick={refresh}>Odśwież</Button>
      </div>
      <div className="cam-review__chips">
        <span className="run-chip is-ok"><strong>{cam.approved}</strong> z {cam.required} zatwierdzonych</span>
        <span className="run-chip"><strong>{cam.sent}</strong> czeka na decyzję</span>
        <span className="run-chip"><strong>{cam.atCam}</strong> u CAM-a</span>
        <span className="run-chip is-new"><strong>{cam.missing}</strong> brak</span>
      </div>
      <p className="muted">{cam.summary}</p>
      {readiness && <Alert tone={readiness.tone} title={readiness.title}>{readiness.text}</Alert>}
      {cam.message && <Alert tone="info">{cam.message}</Alert>}
      {!cam.editable && <p className="muted">Decyzje – tylko w ostatnim uruchomieniu, gdy etap czeka na akceptację.</p>}
      <div className="rd-scroll">
        <table className="rd-table">
          <thead>
            <tr>
              <th>WP</th><th>CAM</th><th>Status</th><th className="num">ETC godz.</th><th className="num">Materiał</th><th className="num">Narzut mat.</th><th className="num">Inne</th><th>Koniec</th><th>Wysłał</th><th>Ocenił</th><th>Uzasadnienie / uwaga</th>
              <th>{cam.editable ? 'Decyzja' : ''}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((i) => (
              <tr key={rowKey(i)}>
                <td><span className="mono">{i.wp}</span> <span className="muted">{i.name}</span>{!i.required && <span className="muted"> (niewymagana)</span>}</td>
                <td>{i.cam}{i.part && <div className="muted">{i.part}</div>}</td>
                <td><StatusBadge tone={TONE[i.tone]} label={i.status} /></td>
                <td className="num mono">{i.etcHours == null ? '–' : formatNumber(i.etcHours)}</td>
                <td className="num mono">{i.material == null ? '–' : `${formatNumber(i.material)} ${i.currency ?? ''}`}</td>
                <td className="num mono">{i.materialOverhead == null ? '–' : `${formatNumber(i.materialOverhead)} ${i.currency ?? ''}`}</td>
                <td className="num mono">{i.other == null ? '–' : `${formatNumber(i.other)} ${i.currency ?? ''}`}</td>
                <td className="mono">{i.finish ?? ''}</td>
                <td className="rd-nowrap">{i.submitted}</td>
                <td className="rd-nowrap">{i.reviewed}</td>
                <td>{i.note}</td>
                <td className="rd-nowrap">
                  {i.status !== 'Do uzupełnienia' && (
                    <Button size="sm" variant="ghost" disabled={busy !== null} onClick={() => setOpened(i)}>
                      {cam.editable && (i.status === 'Wysłana' || i.status === 'Zatwierdzona') ? 'Szczegóły / popraw' : 'Szczegóły'}
                    </Button>
                  )}{' '}
                {cam.editable && (
                  <>
                    {i.status === 'Wysłana' && (
                      <>
                        <Button size="sm" icon="check" busy={busy === rowKey(i)} disabled={busy !== null} onClick={() => void decide(i, 'approve', null)}>Zatwierdź</Button>{' '}
                        <Button size="sm" variant="ghost" disabled={busy !== null} onClick={() => setAsk({ item: i, decision: 'return' })}>Zwróć</Button>
                      </>
                    )}
                    {i.status === 'Zatwierdzona' && (
                      <Button size="sm" variant="ghost" disabled={busy !== null} onClick={() => setAsk({ item: i, decision: 'reopen' })}>Otwórz ponownie</Button>
                    )}
                  </>
                )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {cam.notify && (
        <div className="cam-review__notify">
          <div className="cam-review__head">
            <h3>{cam.notify.title}</h3>
            <span className="ui-grow" />
            {cam.notify.canResend && (
              <Button size="sm" icon="refresh" busy={busy === 'resend'} disabled={busy !== null}
                onClick={() => void act('resend', () => bridge().call('Runs.CamResend', { project: code, pinId, stepNo }, { timeoutMs: 120_000 }))}>
                Wyślij ponownie
              </Button>
            )}
          </div>
          {cam.notify.message && <p className="muted">{cam.notify.message}</p>}
          {cam.notify.rows.length > 0 && (
            <table className="rd-table">
              <thead>
                <tr><th>Kiedy</th><th>CAM</th><th>E-mail</th><th>Wynik</th><th>WP</th><th>Błąd</th></tr>
              </thead>
              <tbody>
                {cam.notify.rows.map((n, k) => (
                  <tr key={k}>
                    <td className="rd-nowrap">{n.when}</td>
                    <td>{n.cam}</td>
                    <td>{n.email}</td>
                    <td><StatusBadge tone={n.tone === 'ok' ? 'ok' : 'warning'} label={n.result} /></td>
                    <td className="mono">{n.wps}</td>
                    <td>{n.message}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
      {ask && (
        <NoteDialog ask={ask} onClose={() => setAsk(null)}
          onSubmit={async (note) => (await (ask.item === null ? newRound(note) : decide(ask.item, ask.decision, note))) && setAsk(null)} />
      )}
      {opened && (
        <CamEstimateDialog code={code} pinId={pinId} stepNo={stepNo} item={opened} editable={cam.editable} onClose={() => setOpened(null)} onCorrect={correct} />
      )}
    </div>
  );
}

/** Uwaga do zwrotu, komentarz do ponownego otwarcia albo do nowej rundy estymacji (min. 10 znaków). */
function NoteDialog({ ask, onClose, onSubmit }: { ask: Ask; onClose: () => void; onSubmit: (note: string) => Promise<unknown> }) {
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const ok = note.trim().length >= MIN_NOTE;
  const ret = ask.decision === 'return';
  const text =
    ask.item === null
      ? { title: 'Nowa runda estymacji', label: 'Komentarz dla CAM-ów – po co nowa runda', action: 'Rozpocznij nową rundę' }
      : ret
        ? { title: `Zwróć estymację WP ${ask.item.wp} do CAM-a`, label: 'Uwaga dla CAM-a', action: 'Zwróć' }
        : { title: `Otwórz ponownie estymację WP ${ask.item.wp}`, label: 'Komentarz – dlaczego otwierasz', action: 'Otwórz ponownie' };
  return (
    <Modal open title={text.title} onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Anuluj</Button>
          <Button variant="primary" busy={busy} disabled={!ok}
            onClick={async () => {
              setBusy(true);
              await onSubmit(note.trim());
              setBusy(false);
            }}>
            {text.action}
          </Button>
        </>
      }>
      {ask.item === null && (
        <p className="muted">
          Wszystkie wysłane i zatwierdzone estymacje programu w tym cyklu wrócą do CAM-ów do poprawy (zatwierdzone wartości w „Harmonogram i budżet”
          zostają do ponownego zatwierdzenia). CAM-owie z zaległościami dostaną e-mail.
        </p>
      )}
      <label className="run-comment">
        <span>{text.label} (min. {MIN_NOTE} znaków)</span>
        <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={3} />
      </label>
      {!ok && note.length > 0 && <p className="muted">Jeszcze {MIN_NOTE - note.trim().length} znaków.</p>}
    </Modal>
  );
}
