import { useState } from 'react';
import type { CamCurrency, CamScope } from '../../bridge/contracts/cam';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, LoadingIndicator, StatusBadge } from '../../ui/components';
import { BADGE, Tiles } from './CamScreen';

const SCOPES: [CamScope, string][] = [['all', 'Razem'], ['labor', 'Robocizna'], ['material', 'Materiały']];
const CURRENCIES: [CamCurrency, string][] = [['program', 'Programu'], ['pln', 'PLN'], ['usd', 'USD']];

/** Wyniki EV CAM-a (tylko odczyt): zakres i waluta, kafelki sum, tabela WP z sumą, odchylenia do wyjaśnienia, uwagi. */
export function ResultsView({ cam, canUseProgramCurrency }: { cam: string; canUseProgramCurrency: boolean }) {
  const [scope, setScope] = useState<CamScope>('all');
  const [currency, setCurrency] = useState<CamCurrency | null>(null);
  const q = useBridgeQuery('Cam.Results', { cam, scope, currency });
  const shown = currency ?? q.data?.currency ?? null;
  const cell = (value: string, tone?: string | null) => <td className={`num mono${tone ? ` cam-tone-${tone}` : ''}`}>{value}</td>;
  return (
    <section className="ui-card">
      <div className="cam-bar">
        <fieldset className="cam-radio">
          <legend>Zakres</legend>
          {SCOPES.map(([v, label]) => (
            <label key={v}><input type="radio" name="cam-scope" checked={scope === v} onChange={() => setScope(v)} /> {label}</label>
          ))}
        </fieldset>
        <fieldset className="cam-radio">
          <legend>Waluta</legend>
          {CURRENCIES.map(([v, label]) => (
            <label key={v} title={v === 'program' ? 'Tylko gdy wszystkie programy CAM-a mają tę samą walutę' : undefined}>
              <input type="radio" name="cam-currency" checked={shown === v} disabled={v === 'program' && !canUseProgramCurrency} onChange={() => setCurrency(v)} /> {label}
            </label>
          ))}
        </fieldset>
      </div>
      {q.error && <Alert tone="error" title="Nie udało się wczytać wyników" action={<Button onClick={q.reload}>Ponów</Button>}>{q.error.message}</Alert>}
      {!q.data && q.loading && <LoadingIndicator label="Wyniki EV…" />}
      {q.data && (
        <>
          <Tiles tiles={q.data.data.tiles} label="Wyniki EV – sumy" />
          <div className="cam-scroll">
            <table className="cam-results" aria-label="Wyniki EV WP">
              <thead>
                <tr>
                  <th>Program</th><th>WP</th><th>Nazwa</th><th>Koniec BL → FC</th>
                  {['% wyk.', '% wyd.', 'BAC', 'BCWS', 'BCWP', 'ACWP', 'CV', 'SV', 'CPI', 'SPI', 'ETC', 'EAC', 'IEAC (CPI)', 'VAC'].map((h) => <th key={h} className="num">{h}</th>)}
                </tr>
              </thead>
              <tbody>
                {q.data.data.rows.map((r) => (
                  <tr key={`${r.program}/${r.wp}`} className={r.isTotal ? 'is-total' : undefined}>
                    <td>{r.program}</td>
                    <td className="mono">{r.wp}</td>
                    <td>{r.name}</td>
                    <td className={`mono${r.finishShifted ? ' cam-tone-warn' : ''}`}>{r.finish}</td>
                    {cell(r.complete)}{cell(r.spent)}{cell(r.bac)}{cell(r.bcws)}{cell(r.bcwp)}{cell(r.acwp)}{cell(r.cv)}{cell(r.sv)}
                    {cell(r.cpi, r.cpiTone)}{cell(r.spi, r.spiTone)}{cell(r.etc)}{cell(r.eac)}{cell(r.ieac)}{cell(r.vac, r.vacNegative ? 'crit' : null)}
                  </tr>
                ))}
                {q.data.data.rows.length === 0 && <tr><td colSpan={18} className="muted">Brak WP z danymi w tej walucie.</td></tr>}
              </tbody>
            </table>
          </div>
          <h3>Odchylenia do wyjaśnienia</h3>
          {q.data.data.deviations.length === 0 ? <p className="muted">Brak – CPI i SPI WP powyżej progów.</p> : (
            <ul className="cam-deviations">
              {q.data.data.deviations.map((d) => (
                <li key={d.title}>
                  <StatusBadge tone={BADGE[d.tone]} label={d.level} /> <strong>{d.title}</strong> – {d.text}
                </li>
              ))}
            </ul>
          )}
          <p className="muted cam-small">{q.data.data.note}</p>
        </>
      )}
    </section>
  );
}
