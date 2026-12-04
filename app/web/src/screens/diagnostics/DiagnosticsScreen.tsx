import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { DiagnosticsMigrations, DiagnosticsPzlProd } from '../../bridge/contracts/diagnostics';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, LoadingIndicator, PageHeader, StatusBadge, useNotify } from '../../ui/components';
import { formatNumber } from '../../ui/format';
import './diagnostics.css';

/**
 * Diagnostyka środowiska – ekran webowy modułu Diagnostics (dotąd ekran WPF): wynik testu stosu (środowisko, pakiety), migracje
 * bazy z przyciskiem „Migracja” i sprawdzenie PZLPROD. Dane – Diagnostics.* (EnvironmentDiagnostics, wspólne z ekranem WPF).
 */
export function DiagnosticsScreen() {
  const { notifyError } = useNotify();
  const q = useBridgeQuery('Diagnostics.Get');
  const [migrations, setMigrations] = useState<DiagnosticsMigrations | null>(null);
  const [pzlProd, setPzlProd] = useState<DiagnosticsPzlProd | null>(null);
  const [busy, setBusy] = useState<'migrate' | 'pzlprod' | null>(null);
  const data = q.data;

  const reload = () => {
    setMigrations(null);
    setPzlProd(null);
    q.reload();
  };
  const migrate = async () => {
    setBusy('migrate');
    try {
      setMigrations(await bridge().call('Diagnostics.Migrate', undefined, { timeoutMs: 600_000 }));
    } catch (error) {
      notifyError('Migracja', error);
    } finally {
      setBusy(null);
    }
  };
  const check = async () => {
    setBusy('pzlprod');
    try {
      setPzlProd(await bridge().call('Diagnostics.CheckPzlProd', undefined, { timeoutMs: 300_000 }));
    } catch (error) {
      notifyError('Sprawdzenie PZLPROD', error);
    } finally {
      setBusy(null);
    }
  };

  const m = migrations ?? data?.migrations;
  const p = pzlProd ?? data?.pzlProd;
  return (
    <div className="ui-page diag">
      <PageHeader title="Diagnostyka" subtitle="Wynik testu stosu, migracje bazy i połączenie z PZLPROD."
        actions={<Button icon="refresh" busy={q.loading} onClick={reload}>Odśwież</Button>} />
      {q.error && (
        <Alert tone="error" title="Nie udało się odczytać diagnostyki" action={<Button onClick={reload}>Ponów</Button>}>
          {q.error.message}
        </Alert>
      )}
      {!data && q.loading && <LoadingIndicator label="Wczytywanie diagnostyki…" />}
      {data && m && p && (
        <>
          <section className="ui-card">
            <h2>Środowisko</h2>
            <dl className="diag-info">
              {data.environment.map((e) => (
                <div key={e.label}><dt>{e.label}</dt><dd>{e.value}</dd></div>
              ))}
            </dl>
            <h3 className="ui-section-title">Pakiety</h3>
            <table className="diag-table">
              <tbody>
                {data.packages.map((pkg) => (
                  <tr key={pkg.name}><td><strong>{pkg.name}</strong></td><td className="mono">{pkg.version}</td><td className="muted">{pkg.location}</td></tr>
                ))}
              </tbody>
            </table>
          </section>
          <section className="ui-card">
            <div className="diag-head">
              <h2>Migracje bazy</h2>
              <span className="ui-grow" />
              <Button variant="primary" busy={busy === 'migrate'} disabled={busy !== null} onClick={() => void migrate()}
                title="Wykonuje brakujące skrypty sql/mssql (wykonane pomija); błąd – skrypt wycofany">Migracja</Button>
            </div>
            <table className="diag-table">
              <tbody>
                {m.scripts.map((s) => (
                  <tr key={s.name}>
                    <td className="mono">{s.name}</td>
                    <td><StatusBadge tone={s.applied ? 'ok' : 'warning'} label={s.status} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            <p className="diag-status">{busy === 'migrate' ? 'Migracja w toku…' : m.status}</p>
          </section>
          <section className="ui-card">
            <div className="diag-head">
              <h2>PZLPROD</h2>
              <span className="ui-grow" />
              <Button busy={busy === 'pzlprod'} disabled={busy !== null || !p.available} onClick={() => void check()}
                title="Liczba wierszy LOG.WBS i WBS_DIC oraz wartości znaczników aktywności Z_ACTIVE i LOEKZ (tylko odczyt, konto AD)">Sprawdź PZLPROD</Button>
            </div>
            <p className="mono">{p.connection}</p>
            {p.flags.length > 0 && (
              <table className="diag-table">
                <tbody>
                  {p.flags.map((f, k) => (
                    <tr key={k}><td className="mono">{f.column}</td><td className="mono">{f.display}</td><td className="muted">{formatNumber(f.rows)} wierszy</td></tr>
                  ))}
                </tbody>
              </table>
            )}
            {(busy === 'pzlprod' || p.status) && <p className="diag-status">{busy === 'pzlprod' ? 'Sprawdzanie PZLPROD…' : p.status}</p>}
          </section>
        </>
      )}
    </div>
  );
}
