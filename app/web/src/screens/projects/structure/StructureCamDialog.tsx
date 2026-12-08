import { useBridgeQuery } from '../../../bridge/hooks';
import { Alert, Button, LoadingIndicator, Modal } from '../../../ui/components';
import { formatNumber } from '../../../ui/format';

// Estymacje CAM WP z tabeli struktury (dwuklik w „Estymacja CAM”): każdy CAM WP – status, wartości w latach, kto i kiedy wysłał
// i ocenił, historia (kto i kiedy zapisywał, wysyłał, zatwierdzał, poprawiał). Tylko podgląd – decyzje w etapie przebiegu „Zatwierdzenie ETC”.

export function StructureCamDialog({ code, rowId, onClose }: { code: string; rowId: string; onClose: () => void }) {
  const q = useBridgeQuery('Projects.CamEstimates', { code, rowId });
  const v = q.data;
  return (
    <Modal open wide title={v ? `Estymacje CAM – WP ${v.wp}${v.entered ? ` [${v.entered}]` : ''}` : 'Estymacje CAM'} onClose={onClose}
      footer={<Button variant="ghost" onClick={onClose}>Zamknij</Button>}>
      {!v && q.loading && <LoadingIndicator label="Wczytywanie estymacji…" />}
      {!v && q.error && <Alert tone="error" title="Nie udało się wczytać estymacji">{q.error.message}</Alert>}
      {v && (
        <div className="sg-cam">
          <p className="muted">
            {v.name} · cykl {v.cycle}
            {v.state && <> · {v.state}</>}
          </p>
          {v.parts.length === 0 && <p className="muted">Żaden CAM nie wprowadził jeszcze estymacji w tym cyklu.</p>}
          {v.parts.map((p) => (
            <section key={p.cam} className="sg-cam__part">
              <h4>
                {p.cam}
                {p.part && <span className="muted"> ({p.part})</span>} · {p.status}
              </h4>
              <p className="muted">
                {p.submitted && <>Wysłał: {p.submitted}</>}
                {p.reviewed && <> · Ocenił: {p.reviewed}</>}
                {p.finish && <> · Koniec: {p.finish}</>}
                {p.note && <> · {p.note}</>}
              </p>
              {p.lines.length > 0 && (
                <table className="rd-table">
                  <thead>
                    <tr><th>Rodzaj</th>{years(p.lines).map((y) => <th key={y} className="num">{y}</th>)}</tr>
                  </thead>
                  <tbody>
                    {labels(p.lines).map((label) => (
                      <tr key={label}>
                        <td>{label}{label !== 'Godziny ETC' && p.currency ? <span className="muted"> ({p.currency})</span> : null}</td>
                        {years(p.lines).map((y) => {
                          const line = p.lines.find((l) => l.label === label && l.year === y);
                          return <td key={y} className="num mono">{line ? formatNumber(line.value) : '–'}</td>;
                        })}
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
              {p.history.length > 0 && (
                <details open>
                  <summary>Historia ({p.history.length})</summary>
                  <table className="rd-table">
                    <thead>
                      <tr><th>Kiedy</th><th>Kto</th><th>Status</th><th>Co się zmieniło</th><th>Komentarz</th></tr>
                    </thead>
                    <tbody>
                      {p.history.map((h, k) => (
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
                </details>
              )}
            </section>
          ))}
        </div>
      )}
    </Modal>
  );
}

const years = (lines: { year: number }[]) => [...new Set(lines.map((l) => l.year))].sort((a, b) => a - b);
const labels = (lines: { label: string }[]) => [...new Set(lines.map((l) => l.label))];
