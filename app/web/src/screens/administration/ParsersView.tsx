import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { AdminView, ConfigSaveResult, Parser, ParserFieldInput, ParserFieldView } from '../../bridge/contracts/administration';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, DataTable, LoadingIndicator, Modal, useNotify, type Column } from '../../ui/components';
import { formatDateTime } from '../../ui/format';
import { ConfirmDelete, RowActions, SaveMessage, useConfigAction, useDone, yesNo } from './SaveMessage';

// Parsery (dotąd ParserEditorViewModel WPF): układ pliku – kolumny → pola z typem i slotem w CAN_Row. Dodanie i zmiana w oknie;
// „Kolumny z pliku…” porównuje z wierszem nagłówków przykładowego pliku (okno pliku otwiera C#), przykłady wartości przy polach.

type Form = { parserId: number | null; version: number | null; code: string; name: string; active: boolean; fields: ParserFieldView[] };

const NEW_PARSER: Form = { parserId: null, version: null, code: '', name: '', active: true, fields: [] };
const text = (value: number | null) => (value == null ? '' : String(value));
const input = ({ sample: _sample, ...field }: ParserFieldView): ParserFieldInput => field;
const formOf = (row: Parser): Form => ({
  parserId: row.parserId, version: row.version, code: row.code, name: row.name, active: row.active,
  fields: row.fields.map((f) => ({ field: f.field, column: f.column, type: f.type, length: text(f.length), padDigits: text(f.padDigits), required: f.required, slot: f.slot ?? '', sample: '' })),
});

export function ParsersView({ data, reload }: { data: AdminView; reload: () => void }) {
  const [editing, setEditing] = useState<{ form: Form; row: Parser | null } | null>(null);
  const [history, setHistory] = useState<Parser | null>(null);
  const [deleting, setDeleting] = useState<Parser | null>(null);
  const after = useDone(reload);
  const edit = (row: Parser) => setEditing({ form: formOf(row), row });
  const used = (code: string) => data.definitions.filter((d) => d.parser === code).map((d) => d.code);

  const columns: Column<Parser>[] = [
    { key: 'code', header: 'Kod', render: (r) => <span className="mono">{r.code}</span>, sortValue: (r) => r.code },
    { key: 'name', header: 'Nazwa', sortValue: (r) => r.name, wrap: true },
    { key: 'slots', header: 'Sloty', render: (r) => <span className="mono">{r.slotUsage}</span> },
    { key: 'fields', header: 'Pól', align: 'right', render: (r) => r.fields.length, sortValue: (r) => r.fields.length },
    { key: 'active', header: 'Aktywny', render: (r) => yesNo(r.active) },
    { key: 'version', header: 'Wersja', align: 'right', sortValue: (r) => r.version },
    {
      key: 'actions', header: '', align: 'right', render: (r) => (
        <RowActions>
          <Button size="sm" variant="ghost" onClick={() => edit(r)}>Zmień</Button>
          <Button size="sm" variant="ghost" icon="history" onClick={() => setHistory(r)}>Historia</Button>
          <Button size="sm" variant="ghost" title="Usuwa parser – historia i dane zapisanych plików zostają" onClick={() => setDeleting(r)}>Usuń</Button>
        </RowActions>
      ),
    },
  ];
  return (
    <section className="ui-card">
      <div className="adm__head">
        <h2>Parsery</h2>
        <span className="ui-grow" />
        <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
        <Button variant="primary" onClick={() => setEditing({ form: NEW_PARSER, row: null })}>Nowy parser</Button>
      </div>
      <SaveMessage result={after.message} />
      <DataTable label="Parsery" columns={columns} rows={data.parsers} rowKey={(r) => r.parserId} onRowClick={edit} />
      {editing && (
        <ParserDialog data={data} initial={editing.form} row={editing.row} onClose={() => setEditing(null)} onDone={(r) => { setEditing(null); after.done(r); }} />
      )}
      {history && <ParserHistory row={history} onClose={() => setHistory(null)} />}
      {deleting && (
        <ConfirmDelete title={`Usunąć parser ${deleting.code}?`} onClose={() => setDeleting(null)}
          onConfirm={() => bridge().call('Admin.DeleteParser', { id: deleting.parserId, version: deleting.version })}
          onDone={(r) => { setDeleting(null); after.done(r); }}>
          <p>Usunąć parser {deleting.code} – {deleting.name}? Historia i dane zapisanych plików zostają; kod można użyć ponownie.</p>
          {used(deleting.code).length > 0 && (
            <Alert tone="warning">Parser wskazują definicje: {used(deleting.code).join(', ')} – najpierw zmień ich parser albo je usuń.</Alert>
          )}
        </ConfirmDelete>
      )}
    </section>
  );
}

function ParserDialog({ data, initial, row, onClose, onDone }: {
  data: AdminView;
  initial: Form;
  row: Parser | null;
  onClose: () => void;
  onDone: (r: ConfigSaveResult) => void;
}) {
  const { notifyError } = useNotify();
  const [form, setForm] = useState<Form>(initial);
  const [fileMessage, setFileMessage] = useState<string | null>(row ? null : 'Kod (np. FORECAST), nazwa i pola – najprościej „Kolumny z pliku…” z przykładowym plikiem źródła.');
  const [reading, setReading] = useState(false);
  const action = useConfigAction(onDone);
  const isNew = form.parserId == null;
  const setField = (index: number, patch: Partial<ParserFieldView>) =>
    setForm((f) => ({
      ...f,
      fields: f.fields.map((x, i) => {
        if (i !== index) return x;
        const next = { ...x, ...patch };
        return next.column.trim() === '' ? { ...next, required: false } : next;
      }),
    }));
  const columnsFromFile = async () => {
    setReading(true);
    try {
      const result = await bridge().call('Admin.ColumnsFromFile', { fields: form.fields.map(input) }, { timeoutMs: 600_000 });
      if (result.done) setForm((f) => ({ ...f, fields: result.fields }));
      setFileMessage(result.message);
    } catch (error) {
      notifyError('Nie udało się odczytać pliku', error);
    } finally {
      setReading(false);
    }
  };
  const save = () =>
    action.run(() => bridge().call('Admin.SaveParser', {
      parserId: form.parserId, version: form.version, code: form.code, name: form.name, active: form.active, fields: form.fields.map(input),
    }));

  return (
    <Modal open wide title={isNew ? 'Nowy parser' : `Zmiana parsera ${initial.code} (wersja ${initial.version})`} onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Anuluj</Button>
          <Button variant="primary" busy={action.busy} disabled={reading} onClick={() => void save()}>Zapisz parser</Button>
        </>
      }>
      <div className="adm-dialog adm-parser-form">
        <div className="adm-grid">
          <label className="adm-field" title="Wielkie litery, cyfry i _ (np. FORECAST); po zapisie nie zmienia się">
            <span>Kod parsera</span>
            <input className="ui-input mono" value={form.code} disabled={!isNew} autoFocus={isNew} onChange={(e) => setForm({ ...form, code: e.target.value })} />
          </label>
          <label className="adm-field"><span>Nazwa</span><input className="ui-input" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
          <label className="adm-check"><input type="checkbox" checked={form.active} onChange={(e) => setForm({ ...form, active: e.target.checked })} /> Aktywny</label>
        </div>
        <p className="muted">{row ? `Dane w stałej tabeli CAN_Row – zajęte sloty: ${row.slotUsage}` : 'Dane w stałej tabeli CAN_Row – pola dostaną sloty przy zapisie'}</p>
        <div className="adm__head">
          <h3 className="ui-section-title">Pola: kolumna w pliku → kolumna w bazie</h3>
          <span className="ui-grow" />
          <Button busy={reading} disabled={action.busy} icon="file"
            title="Porównuje parser z wierszem nagłówków przykładowego pliku: nowe kolumny dochodzą jako pola, przy polach – przykłady wartości"
            onClick={() => void columnsFromFile()}>Kolumny z pliku…</Button>
          <Button disabled={reading} onClick={() => setForm({ ...form, fields: [...form.fields, { field: '', column: '', type: 'text', length: String(data.defaultTextLength), padDigits: '', required: false, slot: '', sample: '' }] })}>
            Dodaj pole
          </Button>
        </div>
        {fileMessage && <Alert tone="info">{fileMessage}</Alert>}
        <div className="adm-scroll">
          <table className="adm-table adm-fields">
            <thead>
              <tr><th>Kolumna w pliku</th><th>Przykład z pliku</th><th>Slot</th><th>Pole w bazie</th><th>Typ</th><th>Długość</th><th>Zera do</th><th>Wymagane</th><th /></tr>
            </thead>
            <tbody>
              {form.fields.length === 0 && (
                <tr><td colSpan={9} className="muted">Brak pól – „Kolumny z pliku…” albo „Dodaj pole”.</td></tr>
              )}
              {form.fields.map((f, i) => {
                const isText = f.type === 'text';
                return (
                  <tr key={i}>
                    <td><input className="ui-input" aria-label="Kolumna w pliku" value={f.column} title="Nazwa nagłówka w pliku (bez rozróżniania wielkości liter); pusta – pole nie jest czytane z pliku" onChange={(e) => setField(i, { column: e.target.value })} /></td>
                    <td className={`adm-sample${f.sample.startsWith('—') ? ' is-missing' : ''}`} title={f.sample}>{f.sample}</td>
                    <td className="mono">{f.slot}</td>
                    <td><input className="ui-input mono" aria-label="Pole w bazie" value={f.field} title="Nazwa pola (w zapytaniach i widokach): litera, potem litery, cyfry i _ (np. InvoiceNumber)" onChange={(e) => setField(i, { field: e.target.value })} /></td>
                    <td>
                      <select className="ui-input" aria-label="Typ" value={f.type} onChange={(e) => setField(i, { type: e.target.value })}>
                        {data.fieldTypes.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
                      </select>
                    </td>
                    <td><input className="ui-input mono" aria-label="Długość" value={f.length} disabled={!isText} title={`Najwięcej znaków tekstu (domyślnie ${data.defaultTextLength})`} onChange={(e) => setField(i, { length: e.target.value })} /></td>
                    <td><input className="ui-input mono" aria-label="Zera do" value={f.padDigits} disabled={!isText} title="Tekst z samych cyfr dopełniany zerami z lewej do tej długości (np. 10 dla numeru elementu kosztowego)" onChange={(e) => setField(i, { padDigits: e.target.value })} /></td>
                    <td className="num">
                      <input type="checkbox" aria-label="Wymagane" checked={f.required} disabled={f.column.trim() === ''} title="Wartość musi być w każdym wierszu – inaczej plik nie przejdzie walidacji" onChange={(e) => setField(i, { required: e.target.checked })} />
                    </td>
                    <td>
                      <Button size="sm" variant="ghost" title="Usuwa pole z parsera – kolumna w bazie i zapisane dane zostają" onClick={() => setForm({ ...form, fields: form.fields.filter((_, k) => k !== i) })}>Usuń</Button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <SaveMessage result={action.result} />
      </div>
    </Modal>
  );
}

function ParserHistory({ row, onClose }: { row: Parser; onClose: () => void }) {
  const q = useBridgeQuery('Admin.ParserHistory', { id: row.parserId });
  return (
    <Modal open wide title={`Historia parsera ${row.code}`} onClose={onClose} footer={<Button onClick={onClose}>Zamknij</Button>}>
      {q.loading && <LoadingIndicator label="Wczytywanie historii…" />}
      {q.error && <Alert tone="error" title="Nie udało się wczytać historii parsera">{q.error.message}</Alert>}
      {q.data && (
        <div className="adm-scroll">
          <table className="adm-table">
            <thead><tr><th>Wersja</th><th>Zapisano</th><th>Kto</th><th>Pól</th><th>Zamknięta</th></tr></thead>
            <tbody>
              {q.data.map((h) => (
                <tr key={h.id}>
                  <td className="num">{h.version}</td><td>{formatDateTime(h.recordedAt)}</td><td>{h.recordedBy}</td>
                  <td className="num">{h.fields.length}</td><td>{h.supersededAt ? `${formatDateTime(h.supersededAt)} · ${h.supersededBy ?? ''}` : ''}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}
