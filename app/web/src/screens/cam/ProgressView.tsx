import { useEffect, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { CamProgress, CamProgressRow } from '../../bridge/contracts/cam';
import { Alert, Button, DataTable, LoadingIndicator, type Column } from '../../ui/components';

/** Postęp estymacji cyklu we wszystkich programach (monitoring finansisty): po programach i po CAM-ach; decyzje – etap przebiegu programu. */
export function ProgressView() {
  const [data, setData] = useState<CamProgress | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const load = async (refresh: boolean) => {
    setBusy(true);
    setError(null);
    try {
      setData(await bridge().call('Cam.Progress', { refresh }, { timeoutMs: 600_000 }));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  useEffect(() => void load(false), []);

  const columns = (name: string): Column<CamProgressRow>[] => [
    { key: 'name', header: name, sortValue: (r) => r.name, render: (r) => (r.name === 'Razem' ? <strong>{r.name}</strong> : r.name) },
    { key: 'required', header: 'Wymagane', align: 'right', sortValue: (r) => r.required },
    { key: 'approved', header: 'Zatwierdzone', align: 'right', sortValue: (r) => r.approved },
    { key: 'sent', header: 'Wysłane (do decyzji)', align: 'right', sortValue: (r) => r.sent },
    { key: 'atCam', header: 'U CAM-a', align: 'right', sortValue: (r) => r.atCam },
    { key: 'missing', header: 'Brak', align: 'right', sortValue: (r) => r.missing },
    { key: 'percent', header: '% zatwierdzonych', align: 'right', render: (r) => <strong className={`cam-tone-${r.tone || 'none'}`}>{r.percent}</strong> },
  ];
  return (
    <section className="ui-card">
      <div className="cam-head">
        <p>{data?.summary}</p>
        <span className="ui-grow" />
        <Button icon="refresh" variant="ghost" size="sm" busy={busy} onClick={() => void load(true)}>Odśwież</Button>
      </div>
      {error && <Alert tone="error" title="Nie udało się wczytać postępu" action={<Button onClick={() => void load(true)}>Ponów</Button>}>{error}</Alert>}
      {!data && busy && <LoadingIndicator label="Postęp estymacji – struktury programów…" />}
      {data && (
        <>
          <h3>Po programach</h3>
          <DataTable columns={columns('Program')} rows={data.byProgram} rowKey={(r) => r.name} label="Postęp po programach" />
          <h3>Po CAM-ach</h3>
          <DataTable columns={columns('CAM')} rows={data.byCam} rowKey={(r) => r.name} label="Postęp po CAM-ach" />
          <p className="muted">Wymagane – WP z CAM-em, niezakończone. U CAM-a – szkic albo zwrócona; brak – bez zapisanej estymacji w cyklu.</p>
        </>
      )}
    </section>
  );
}
