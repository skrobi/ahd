import { useEffect, useState } from 'react';
import type { RunCamDetail, RunCamItem, RunCamLineEdit } from '../../../bridge/contracts/runDetails';
import { useBridgeQuery } from '../../../bridge/hooks';
import { Alert, Button, LoadingIndicator, Modal } from '../../../ui/components';
import { formatNumber } from '../../../ui/format';
import { changedLines, editRow, hasErrors, toCorrection, type CorrectionRow } from './camCorrection';

// Estymacja części WP w panelu Zatwierdzanie ETC: wartości lat CAM-a, prognoza, uzasadnienie i historia (kto i kiedy zapisywał, wysyłał,
// oceniał, poprawiał). Gdy decyzje są możliwe, a estymacja wysłana albo zatwierdzona – „Popraw i zatwierdź” z wymaganym komentarzem.

const MIN_NOTE = 10;

type Props = {
  code: string;
  pinId: number;
  stepNo: number;
  item: RunCamItem;
  editable: boolean;
  onClose: () => void;
  /** Poprawa i zatwierdzenie; true – zapisane (okno się zamyka). */
  onCorrect: (detail: RunCamDetail, lines: RunCamLineEdit[], comment: string) => Promise<boolean>;
};

export function CamEstimateDialog({ code, pinId, stepNo, item, editable, onClose, onCorrect }: Props) {
  const q = useBridgeQuery('Runs.CamDetail', { project: code, pinId, stepNo, wp: item.wp, cam: item.cam });
  const detail = q.data ?? null;
  const [rows, setRows] = useState<CorrectionRow[]>([]);
  const [correcting, setCorrecting] = useState(false);
  const [comment, setComment] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => setRows(detail ? toCorrection(detail.lines) : []), [detail]);

  const canCorrect = editable && detail?.canCorrect === true;
  const changes = changedLines(rows);
  const ready = changes.length > 0 && !hasErrors(rows) && comment.trim().length >= MIN_NOTE;
  const save = async () => {
    if (!detail) return;
    setBusy(true);
    const ok = await onCorrect(detail, changes, comment.trim());
    setBusy(false);
    if (ok) onClose();
  };

  return (
    <Modal open wide title={`Estymacja WP ${item.wp} – CAM ${item.cam}${item.part ? ` (${item.part})` : ''}`} onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Zamknij</Button>
          {canCorrect && !correcting && <Button onClick={() => setCorrecting(true)}>Popraw wartości…</Button>}
          {correcting && <Button variant="primary" icon="check" busy={busy} disabled={!ready} onClick={() => void save()}>Popraw i zatwierdź</Button>}
        </>
      }>
      {!detail && q.loading && <LoadingIndicator label="Wczytywanie estymacji…" />}
      {!detail && q.error && <Alert tone="error" title="Nie udało się wczytać estymacji">{q.error.message}</Alert>}
      {detail && (
        <div className="cam-estimate">
          <p className="muted">
            {detail.name} · status: <strong>{detail.status}</strong>
            {detail.forecast && <> · prognoza: <span className="mono">{detail.forecast}</span></>}
          </p>
          {detail.justification && <p>Uzasadnienie CAM-a: {detail.justification}</p>}
          {detail.lines.length === 0 ? (
            <p className="muted">CAM nie zapisał jeszcze estymacji.</p>
          ) : (
            <table className="rd-table">
              <thead>
                <tr><th>Rodzaj</th><th>Rok</th><th className="num">Propozycja</th><th className="num">Wartość CAM-a</th>{correcting && <th className="num">Poprawka Finansów</th>}</tr>
              </thead>
              <tbody>
                {rows.map((r, k) => (
                  <tr key={`${r.kind}${r.year}`}>
                    <td>{r.label}{r.kind !== 'H' && detail.currency ? <span className="muted"> ({detail.currency})</span> : null}</td>
                    <td className="mono">{r.year}</td>
                    <td className="num mono">{r.proposal == null ? '–' : formatNumber(r.proposal)}</td>
                    <td className="num mono">{formatNumber(r.original)}</td>
                    {correcting && (
                      <td className="num">
                        <input className={`cam-estimate__input${r.value !== r.original ? ' is-changed' : ''}`} value={r.text} aria-label={`${r.label} ${r.year}`}
                          onChange={(e) => setRows(rows.map((x, i) => (i === k ? editRow(x, e.target.value) : x)))} />
                        {r.error && <div className="cam-estimate__error">{r.error}</div>}
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {correcting && (
            <label className="run-comment">
              <span>Komentarz – co i dlaczego poprawiasz (min. {MIN_NOTE} znaków; CAM zobaczy go w historii)</span>
              <textarea value={comment} onChange={(e) => setComment(e.target.value)} rows={2} />
            </label>
          )}
          {correcting && changes.length === 0 && <p className="muted">Zmień wartość co najmniej jednego roku.</p>}
          <h4>Historia</h4>
          {detail.history.length === 0 ? (
            <p className="muted">Brak zdarzeń.</p>
          ) : (
            <table className="rd-table">
              <thead>
                <tr><th>Kiedy</th><th>Kto</th><th>Status</th><th>Co się zmieniło</th><th>Komentarz</th></tr>
              </thead>
              <tbody>
                {detail.history.map((h, k) => (
                  <tr key={k}>
                    <td className="rd-nowrap">{h.when}</td>
                    <td className="rd-nowrap">{h.by}</td>
                    <td>{h.status}</td>
                    <td>{h.summary}</td>
                    <td>{h.comment}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </Modal>
  );
}
