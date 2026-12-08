import { useState } from 'react';
import type { CamWorkRow, CamWorklist } from '../../bridge/contracts/cam';
import { Button, DataTable, StatusBadge, useNotify, type Column } from '../../ui/components';
import { BADGE } from './CamScreen';
import { EstimateDialog } from './EstimateDialog';

/** Lista zadań cyklu CAM-a: status, WP, czego brakuje, stan, ETC; „Uzupełnij / Kontynuuj / Popraw / Podgląd” – formularz WP w oknie. */
export function WorklistView({ list, onChanged, prepare }: { list: CamWorklist; onChanged: () => void; prepare: (project: string) => Promise<void> }) {
  const { notifyError } = useNotify();
  const [onlyToDo, setOnlyToDo] = useState(true);
  const [open, setOpen] = useState<CamWorkRow | null>(null);
  const [preparing, setPreparing] = useState<string | null>(null);
  /** Otwarcie WP – program bez produkcji i kosztów najpierw doczytany. */
  const openRow = async (row: CamWorkRow) => {
    setPreparing(`${row.project}/${row.wp}`);
    try {
      await prepare(row.project);
      setOpen(row);
    } catch (e) {
      notifyError(`Nie udało się doczytać danych programu ${row.project}`, e);
    } finally {
      setPreparing(null);
    }
  };
  const rows = onlyToDo ? list.rows.filter((r) => r.toDo) : list.rows;
  const columns: Column<CamWorkRow>[] = [
    { key: 'status', header: 'Status', sortValue: (r) => r.status, render: (r) => <StatusBadge tone={BADGE[r.tone]} label={r.status} /> },
    {
      key: 'wp', header: 'WP', wrap: true, sortValue: (r) => r.name, render: (r) => (
        <>
          <strong>{r.name}</strong>
          <div className="muted cam-small">{r.code}</div>
          {list.pending.includes(r.project) && <div className="muted cam-small">Produkcja i koszty programu – doczytywane…</div>}
        </>
      ),
    },
    { key: 'missing', header: 'Do uzupełnienia', wrap: true, render: (r) => r.missing },
    { key: 'state', header: 'Stan', wrap: true, render: (r) => r.state },
    { key: 'hours', header: 'ETC godziny', align: 'right', render: (r) => <span className="mono">{r.etcHours}</span> },
    { key: 'material', header: 'ETC materiały', align: 'right', render: (r) => <span className="mono">{r.etcMaterial}</span> },
    { key: 'overhead', header: 'ETC narzut mat.', align: 'right', render: (r) => <span className="mono">{r.etcOverhead}</span> },
    { key: 'other', header: 'ETC inne', align: 'right', render: (r) => <span className="mono">{r.etcOther}</span> },
    {
      key: 'action', header: '', align: 'right', render: (r) => (
        <span onClick={(e) => e.stopPropagation()}>
          <Button size="sm" variant={r.toDo ? 'primary' : 'ghost'} busy={preparing === `${r.project}/${r.wp}`} onClick={() => void openRow(r)}>{r.action}</Button>
        </span>
      ),
    },
  ];
  return (
    <section className="ui-card">
      <div className="cam-head">
        <p>{list.progressText}</p>
        <span className="ui-grow" />
        <label className="cam-check">
          <input type="checkbox" checked={onlyToDo} onChange={(e) => setOnlyToDo(e.target.checked)} /> Tylko do zrobienia
        </label>
      </div>
      <DataTable columns={columns} rows={rows} rowKey={(r) => `${r.project}/${r.wp}`} label="Estymacje WP" onRowClick={(r) => void openRow(r)}
        empty={<p className="muted">{onlyToDo && list.rows.length > 0 ? 'Wszystkie estymacje cyklu wysłane albo zatwierdzone – odznacz „Tylko do zrobienia”, aby je zobaczyć.' : 'Brak WP w cyklu.'}</p>} />
      {open && (
        <EstimateDialog cam={list.cam} project={open.project} wp={open.wp}
          onClose={(changed) => {
            setOpen(null);
            if (changed) onChanged();
          }} />
      )}
    </section>
  );
}
