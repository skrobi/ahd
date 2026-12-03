import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { AdminView, ConfigSaveResult, Parser, ParserFieldInput, ParserFieldView } from '../../bridge/contracts/administration';
import { Button, DataTable, useNotify, type Column } from '../../ui/components';
import { formatDateTime } from '../../ui/format';
import { SaveMessage, yesNo } from './SaveMessage';

// Parsery (dotąd ParserEditorViewModel WPF): układ pliku – kolumny → pola z typem i slotem w CAN_Row; „Kolumny z pliku…”
// porównuje z wierszem nagłówków przykładowego pliku (okno pliku otwiera C#), przykłady wartości przy polach.

type Form = { parserId: number | null; version: number | null; code: string; name: string; active: boolean; fields: ParserFieldView[] };

const NEW_PARSER: Form = { parserId: null, version: null, code: '', name: '', active: true, fields: [] };
const text = (value: number | null) => (value == null ? '' : String(value));
const input = ({ sample: _sample, ...field }: ParserFieldView): ParserFieldInput => field;

export function ParsersView({ data, reload }: { data: AdminView; reload: () => void }) {
  const { notifyError } = useNotify();
  const [form, setForm] = useState<Form>(NEW_PARSER);
  const [history, setHistory] = useState<Parser[]>([]);
  const [message, setMessage] = useState<ConfigSaveResult | string | null>(null);
  const [busy, setBusy] = useState<'save' | 'file' | null>(null);
  const isNew = form.parserId == null;
  const selected = data.parsers.find((p) => p.parserId === form.parserId);

  const select = async (row: Parser) => {
    setForm({
      parserId: row.parserId, version: row.version, code: row.code, name: row.name, active: row.active,
      fields: row.fields.map((f) => ({ field: f.field, column: f.column, type: f.type, length: text(f.length), padDigits: text(f.padDigits), required: f.required, slot: f.slot ?? '', sample: '' })),
    });
    setMessage(null);
    setHistory([]);
    try {
      setHistory(await bridge().call('Admin.ParserHistory', { id: row.parserId }));
    } catch (error) {
      setMessage(`Nie udało się wczytać historii parsera: ${(error as Error).message}`);
    }
  };
  const setField = (index: number, patch: Partial<ParserFieldView>) =>
    setForm((f) => ({
      ...f,
      fields: f.fields.map((x, i) => {
        if (i !== index) return x;
        const next = { ...x, ...patch };
        return next.column.trim() === '' ? { ...next, required: false } : next;
      }),
    }));

  const save = async () => {
    setBusy('save');
    try {
      const result = await bridge().call('Admin.SaveParser', {
        parserId: form.parserId, version: form.version, code: form.code, name: form.name, active: form.active, fields: form.fields.map(input),
      });
      setMessage(result);
      if (!result.success) return;
      const code = isNew ? form.code.trim().toUpperCase() : form.code;
      reload();
      const fresh = (await bridge().call('Admin.Get')).parsers.find((p) => p.code === code);
      if (fresh) await select(fresh);
      setMessage(result);
    } catch (error) {
      notifyError('Zapis nieudany', error);
    } finally {
      setBusy(null);
    }
  };
  const columnsFromFile = async () => {
    setBusy('file');
    try {
      const result = await bridge().call('Admin.ColumnsFromFile', { fields: form.fields.map(input) }, { timeoutMs: 600_000 });
      if (result.done) setForm((f) => ({ ...f, fields: result.fields }));
      setMessage(result.message);
    } catch (error) {
      notifyError('Nie udało się odczytać pliku', error);
    } finally {
      setBusy(null);
    }
  };

  const columns: Column<Parser>[] = [
    { key: 'code', header: 'Kod', render: (r) => <span className="mono">{r.code}</span>, sortValue: (r) => r.code },
    { key: 'name', header: 'Nazwa', sortValue: (r) => r.name, wrap: true },
    { key: 'slots', header: 'Sloty', render: (r) => <span className="mono">{r.slotUsage}</span> },
    { key: 'fields', header: 'Pól', align: 'right', sortValue: (r) => r.fields.length },
    { key: 'active', header: 'Aktywny', render: (r) => yesNo(r.active) },
    { key: 'version', header: 'Wersja', align: 'right', sortValue: (r) => r.version },
  ];
  return (
    <div className="adm__body">
      <section className="ui-card">
        <div className="adm__head">
          <h2>Parsery</h2>
          <span className="ui-grow" />
          <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
          <Button onClick={() => {
            setForm(NEW_PARSER);
            setHistory([]);
            setMessage('Nowy parser: kod (np. FORECAST), nazwa i pola – najprościej „Kolumny z pliku…” z przykładowym plikiem źródła.');
          }}>Nowy parser</Button>
        </div>
        <DataTable label="Parsery" columns={columns} rows={data.parsers} rowKey={(r) => r.parserId} selectedKey={form.parserId} onRowClick={(r) => void select(r)} />
      </section>
      <section className="ui-card adm-form">
        <h2>{isNew ? 'Nowy parser' : `Zmiana parsera ${form.code} (wersja ${form.version})`}</h2>
        <div className="adm-grid">
          <label className="adm-field" title="Wielkie litery, cyfry i _ (np. FORECAST); po zapisie nie zmienia się">
            <span>Kod parsera</span>
            <input className="ui-input mono" value={form.code} disabled={!isNew} onChange={(e) => setForm({ ...form, code: e.target.value })} />
          </label>
          <label className="adm-field"><span>Nazwa</span><input className="ui-input" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
          <label className="adm-check"><input type="checkbox" checked={form.active} onChange={(e) => setForm({ ...form, active: e.target.checked })} /> Aktywny</label>
        </div>
        <p className="muted">
          {isNew || !selected ? 'Dane w stałej tabeli CAN_Row – pola dostaną sloty przy zapisie' : `Dane w stałej tabeli CAN_Row – zajęte sloty: ${selected.slotUsage}`}
        </p>
        <div className="adm__head">
          <h3 className="ui-section-title">Pola: kolumna w pliku → kolumna w bazie</h3>
          <span className="ui-grow" />
          <Button busy={busy === 'file'} disabled={busy !== null} icon="file"
            title="Porównuje parser z wierszem nagłówków przykładowego pliku: nowe kolumny dochodzą jako pola, przy polach – przykłady wartości"
            onClick={() => void columnsFromFile()}>Kolumny z pliku…</Button>
          <Button disabled={busy !== null} onClick={() => setForm({ ...form, fields: [...form.fields, { field: '', column: '', type: 'text', length: String(data.defaultTextLength), padDigits: '', required: false, slot: '', sample: '' }] })}>
            Dodaj pole
          </Button>
        </div>
        <div className="adm-scroll">
          <table className="adm-table adm-fields">
            <thead>
              <tr><th>Kolumna w pliku</th><th>Przykład z pliku</th><th>Slot</th><th>Pole w bazie</th><th>Typ</th><th>Długość</th><th>Zera do</th><th>Wymagane</th><th /></tr>
            </thead>
            <tbody>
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
        <div className="ui-toolbar">
          <Button variant="primary" busy={busy === 'save'} disabled={busy !== null} onClick={() => void save()}>Zapisz parser</Button>
        </div>
        <SaveMessage result={message} />
        {history.length > 0 && (
          <>
            <h3 className="ui-section-title">Historia parsera</h3>
            <div className="adm-scroll">
              <table className="adm-table">
                <thead><tr><th>Wersja</th><th>Zapisano</th><th>Kto</th><th>Pól</th><th>Zamknięta</th></tr></thead>
                <tbody>
                  {history.map((h) => (
                    <tr key={h.id}>
                      <td className="num">{h.version}</td><td>{formatDateTime(h.recordedAt)}</td><td>{h.recordedBy}</td>
                      <td className="num">{h.fields.length}</td><td>{h.supersededAt ? formatDateTime(h.supersededAt) : ''}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}
      </section>
    </div>
  );
}
