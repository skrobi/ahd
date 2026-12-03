import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { AdminView, ConfigSaveResult, DefinitionInput, LocationInput, SourceDefinition, SourceLocation } from '../../bridge/contracts/administration';
import { useBridgeEvent, useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, DataTable, LoadingIndicator, Modal, PageHeader, Sidebar, useNotify, type Column, type SidebarItem } from '../../ui/components';
import { formatDateTime } from '../../ui/format';
import { ParsersView } from './ParsersView';
import { SaveMessage, yesNo } from './SaveMessage';
import './administration.css';

export type AdministrationTab = 'definitions' | 'parsers' | 'locations';

/**
 * Administracja (F08) – ekran webowy modułu Administration (dotąd ekran WPF): definicje źródeł (#/administration), parsery
 * (#/administration/parsers) i lokalizacje RABIT (#/administration/locations), z historią wersji. Dane i zapis – Admin.*
 * (SourceConfigService: walidacja, konflikt wersji, dziennik).
 */
export function AdministrationScreen({ tab }: { tab: AdministrationTab }) {
  const q = useBridgeQuery('Admin.Get');
  useBridgeEvent('Screen.Activated', q.reload);
  const items: SidebarItem[] = [
    { key: 'definitions', label: 'Definicje źródeł', to: '/administration', icon: 'file' },
    { key: 'parsers', label: 'Parsery', to: '/administration/parsers', icon: 'layers' },
    { key: 'locations', label: 'Lokalizacje RABIT', to: '/administration/locations', icon: 'folder' },
  ];
  return (
    <div className="ui-page adm">
      <PageHeader title="Administracja" subtitle="Definicje źródeł RABIT, parsery plików i lokalizacje folderów. Role i grupy AD – później." />
      <Sidebar items={items} active={tab} label="Widoki administracji" horizontal />
      {q.error && (
        <Alert tone="error" title="Nie udało się wczytać konfiguracji" action={<Button onClick={q.reload}>Ponów</Button>}>
          {q.error.message}
        </Alert>
      )}
      {!q.data && q.loading && <LoadingIndicator label="Wczytywanie definicji źródeł, parserów i lokalizacji…" />}
      {q.data && tab === 'definitions' && <DefinitionsView data={q.data} reload={q.reload} />}
      {q.data && tab === 'parsers' && <ParsersView data={q.data} reload={q.reload} />}
      {q.data && tab === 'locations' && <LocationsView data={q.data} reload={q.reload} />}
    </div>
  );
}

type ViewProps = { data: AdminView; reload: () => void };

const NEW_DEFINITION: DefinitionInput = { definitionId: null, version: null, code: '', prefix: '', reportType: '', parser: '', active: true };

function DefinitionsView({ data, reload }: ViewProps) {
  const { notifyError } = useNotify();
  const [form, setForm] = useState<DefinitionInput>(NEW_DEFINITION);
  const [history, setHistory] = useState<SourceDefinition[]>([]);
  const [message, setMessage] = useState<ConfigSaveResult | string | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirm, setConfirm] = useState(false);
  const set = (patch: Partial<DefinitionInput>) => setForm((f) => ({ ...f, ...patch }));

  const select = async (row: SourceDefinition) => {
    setForm({ definitionId: row.definitionId, version: row.version, code: row.code, prefix: row.prefix, reportType: row.reportType, parser: row.parser, active: row.active });
    setMessage(null);
    setHistory([]);
    try {
      setHistory(await bridge().call('Admin.DefinitionHistory', { id: row.definitionId }));
    } catch (error) {
      notifyError('Nie udało się wczytać historii definicji', error);
    }
  };
  const clear = (text: string | null) => {
    setForm(NEW_DEFINITION);
    setHistory([]);
    setMessage(text);
  };
  const run = async (call: () => Promise<ConfigSaveResult>) => {
    setBusy(true);
    try {
      const result = await call();
      if (result.success) {
        reload();
        clear(null);
      }
      setMessage(result);
      return result.success;
    } catch (error) {
      notifyError('Zapis nieudany', error);
      return false;
    } finally {
      setBusy(false);
    }
  };
  const parsers = [
    { value: '', label: 'brak – tylko wersja pliku (bez danych)' },
    ...data.parsers.map((p) => ({ value: p.code, label: `${p.code} – ${p.name}${p.active ? '' : ' (nieaktywny)'}` })),
  ];
  if (form.parser && !parsers.some((p) => p.value === form.parser)) parsers.push({ value: form.parser, label: `${form.parser} (brak parsera)` });

  const columns: Column<SourceDefinition>[] = [
    { key: 'code', header: 'Kod', render: (r) => <span className="mono">{r.code}</span>, sortValue: (r) => r.code },
    { key: 'prefix', header: 'Prefiks', render: (r) => <span className="mono">{r.prefix}</span>, sortValue: (r) => r.prefix },
    { key: 'type', header: 'Typ raportu', sortValue: (r) => r.reportType, wrap: true },
    { key: 'parser', header: 'Parser', render: (r) => r.parser || '–', sortValue: (r) => r.parser },
    { key: 'active', header: 'Aktywna', render: (r) => yesNo(r.active) },
    { key: 'version', header: 'Wersja', align: 'right', sortValue: (r) => r.version },
  ];
  return (
    <div className="adm__body">
      <section className="ui-card">
        <div className="adm__head">
          <h2>Definicje źródeł</h2>
          <span className="ui-grow" />
          <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
          <Button onClick={() => clear('Nowa definicja – kod, prefiks nazwy pliku i parser (układ kolumn pilnuje parser).')}>Nowa definicja</Button>
        </div>
        <DataTable label="Definicje źródeł" columns={columns} rows={data.definitions} rowKey={(r) => r.definitionId}
          selectedKey={form.definitionId} onRowClick={(r) => void select(r)} />
      </section>
      <section className="ui-card adm-form">
        <h2>{form.definitionId == null ? 'Nowa definicja źródła' : `Zmiana definicji ${form.code} (wersja ${form.version})`}</h2>
        <div className="adm-grid">
          <label className="adm-field"><span>Kod źródła</span><input className="ui-input mono" value={form.code} onChange={(e) => set({ code: e.target.value })} /></label>
          <label className="adm-field" title="Początek nazwy pliku, np. ACTUALS_ (wszystkie ACTUALS_…) albo ACTUALS_PAF; wygrywa najdłuższy pasujący prefiks">
            <span>Prefiks pliku</span><input className="ui-input mono" value={form.prefix} onChange={(e) => set({ prefix: e.target.value })} />
          </label>
          <label className="adm-field"><span>Typ raportu</span><input className="ui-input" value={form.reportType} onChange={(e) => set({ reportType: e.target.value })} /></label>
          <label className="adm-field" title="Parser pilnuje układu kolumn pliku, typów i pól wymaganych (widok Parsery); „brak” – tylko wersja pliku, bez danych">
            <span>Parser</span>
            <select className="ui-input" value={form.parser} onChange={(e) => set({ parser: e.target.value })}>
              {parsers.map((p) => <option key={p.value} value={p.value}>{p.label}</option>)}
            </select>
          </label>
          <label className="adm-check"><input type="checkbox" checked={form.active} onChange={(e) => set({ active: e.target.checked })} /> Aktywna</label>
        </div>
        <div className="ui-toolbar">
          <Button variant="primary" busy={busy} onClick={() => void run(() => bridge().call('Admin.SaveDefinition', form))}>Zapisz definicję</Button>
          {form.definitionId != null && (
            <Button variant="danger" disabled={busy} title="Usuwa wybraną definicję – historia i zaimportowane dane zostają" onClick={() => setConfirm(true)}>Usuń definicję</Button>
          )}
        </div>
        <SaveMessage result={message} />
        {history.length > 0 && <DefinitionHistory rows={history} />}
      </section>
      {confirm && form.definitionId != null && form.version != null && (
        <Modal open title={`Usunąć definicję ${form.code}?`} onClose={() => setConfirm(false)}
          footer={
            <>
              <Button variant="ghost" onClick={() => setConfirm(false)}>Anuluj</Button>
              <Button variant="danger" busy={busy} onClick={async () => {
                const id = form.definitionId!, version = form.version!;
                await run(() => bridge().call('Admin.DeleteDefinition', { definitionId: id, version }));
                setConfirm(false);
              }}>Potwierdź usunięcie</Button>
            </>
          }>
          <p>Usunąć definicję {form.code} (prefiks {form.prefix})? Pliki o tym prefiksie nie będą importowane; historia i zaimportowane dane zostają.</p>
        </Modal>
      )}
    </div>
  );
}

function DefinitionHistory({ rows }: { rows: SourceDefinition[] }) {
  return (
    <>
      <h3 className="ui-section-title">Historia definicji</h3>
      <div className="adm-scroll">
        <table className="adm-table">
          <thead><tr><th>Wersja</th><th>Zapisano</th><th>Kto</th><th>Zamknięta</th><th>Prefiks</th><th>Parser</th><th>Aktywna</th></tr></thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.id}>
                <td className="num">{r.version}</td><td>{formatDateTime(r.recordedAt)}</td><td>{r.recordedBy}</td>
                <td>{r.supersededAt ? formatDateTime(r.supersededAt) : ''}</td><td className="mono">{r.prefix}</td><td>{r.parser || '–'}</td><td>{yesNo(r.active)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}

const NEW_LOCATION: LocationInput = { locationId: null, version: null, name: '', path: '', active: true };

function LocationsView({ data, reload }: ViewProps) {
  const { notifyError } = useNotify();
  const [form, setForm] = useState<LocationInput>(NEW_LOCATION);
  const [message, setMessage] = useState<ConfigSaveResult | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (patch: Partial<LocationInput>) => setForm((f) => ({ ...f, ...patch }));
  const save = async () => {
    setBusy(true);
    try {
      const result = await bridge().call('Admin.SaveLocation', form);
      if (result.success) {
        reload();
        setForm(NEW_LOCATION);
      }
      setMessage(result);
    } catch (error) {
      notifyError('Zapis nieudany', error);
    } finally {
      setBusy(false);
    }
  };
  const columns: Column<SourceLocation>[] = [
    { key: 'name', header: 'Nazwa', sortValue: (r) => r.name },
    { key: 'path', header: 'Ścieżka', render: (r) => <span className="mono">{r.path}</span>, sortValue: (r) => r.path, wrap: true },
    { key: 'active', header: 'Aktywna', render: (r) => yesNo(r.active) },
    { key: 'at', header: 'Zmieniono', render: (r) => formatDateTime(r.recordedAt), sortValue: (r) => r.recordedAt },
  ];
  return (
    <div className="adm__body">
      <section className="ui-card">
        <div className="adm__head">
          <h2>Lokalizacje RABIT</h2>
          <span className="ui-grow" />
          <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
          <Button onClick={() => { setForm(NEW_LOCATION); setMessage(null); }}>Nowa lokalizacja</Button>
        </div>
        <DataTable label="Lokalizacje RABIT" columns={columns} rows={data.locations} rowKey={(r) => r.locationId} selectedKey={form.locationId}
          onRowClick={(r) => { setForm({ locationId: r.locationId, version: r.version, name: r.name, path: r.path, active: r.active }); setMessage(null); }} />
      </section>
      <section className="ui-card adm-form">
        <h2>{form.locationId == null ? 'Nowa lokalizacja' : `Zmiana lokalizacji ${form.name}`}</h2>
        <div className="adm-grid">
          <label className="adm-field"><span>Nazwa</span><input className="ui-input" value={form.name} onChange={(e) => set({ name: e.target.value })} /></label>
          <label className="adm-field adm-field--wide">
            <span>Ścieżka</span>
            <input className="ui-input mono" value={form.path} onChange={(e) => set({ path: e.target.value })} />
            <small className="muted">Ścieżka WebDAV (\\host@SSL\DavWWWRoot\sites\…) albo link do folderu SharePoint z przeglądarki – zostanie zamieniony na ścieżkę WebDAV.</small>
          </label>
          <label className="adm-check"><input type="checkbox" checked={form.active} onChange={(e) => set({ active: e.target.checked })} /> Aktywna</label>
        </div>
        <div className="ui-toolbar">
          <Button variant="primary" busy={busy} onClick={() => void save()}>Zapisz lokalizację</Button>
        </div>
        <SaveMessage result={message} />
      </section>
    </div>
  );
}
