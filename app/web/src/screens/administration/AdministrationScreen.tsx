import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { AdminView, ConfigSaveResult, DefinitionInput, LocationInput, SourceDefinition, SourceLocation } from '../../bridge/contracts/administration';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, DataTable, LoadingIndicator, Modal, PageHeader, Sidebar, type Column, type SidebarItem } from '../../ui/components';
import { formatDateTime } from '../../ui/format';
import { ParsersView } from './ParsersView';
import { ConfirmDelete, RowActions, SaveMessage, useConfigAction, useDone, yesNo } from './SaveMessage';
import './administration.css';

export type AdministrationTab = 'definitions' | 'parsers' | 'locations';

/**
 * Administracja (F08) – ekran webowy modułu Administration (dotąd ekran WPF): definicje źródeł (#/administration), parsery
 * (#/administration/parsers) i lokalizacje RABIT (#/administration/locations). Lista z akcjami wiersza; dodanie, zmiana,
 * historia i usunięcie – w osobnych oknach. Dane i zapis – Admin.* (SourceConfigService: walidacja, konflikt wersji, dziennik).
 */
export function AdministrationScreen({ tab }: { tab: AdministrationTab }) {
  const q = useBridgeQuery('Admin.Get');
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

export const NEW_DEFINITION: DefinitionInput = { definitionId: null, version: null, code: '', prefix: '', reportType: '', parser: '', active: true };

function DefinitionsView({ data, reload }: ViewProps) {
  const [editing, setEditing] = useState<DefinitionInput | null>(null);
  const [history, setHistory] = useState<SourceDefinition | null>(null);
  const [deleting, setDeleting] = useState<SourceDefinition | null>(null);
  const after = useDone(reload);
  const edit = (r: SourceDefinition) =>
    setEditing({ definitionId: r.definitionId, version: r.version, code: r.code, prefix: r.prefix, reportType: r.reportType, parser: r.parser, active: r.active });

  const columns: Column<SourceDefinition>[] = [
    { key: 'code', header: 'Kod', render: (r) => <span className="mono">{r.code}</span>, sortValue: (r) => r.code },
    { key: 'prefix', header: 'Prefiks', render: (r) => <span className="mono">{r.prefix}</span>, sortValue: (r) => r.prefix },
    { key: 'type', header: 'Typ raportu', sortValue: (r) => r.reportType, wrap: true },
    { key: 'parser', header: 'Parser', render: (r) => r.parser || '–', sortValue: (r) => r.parser },
    { key: 'active', header: 'Aktywna', render: (r) => yesNo(r.active) },
    { key: 'version', header: 'Wersja', align: 'right', sortValue: (r) => r.version },
    {
      key: 'actions', header: '', align: 'right', render: (r) => (
        <RowActions>
          <Button size="sm" variant="ghost" onClick={() => edit(r)}>Zmień</Button>
          <Button size="sm" variant="ghost" icon="history" onClick={() => setHistory(r)}>Historia</Button>
          <Button size="sm" variant="ghost" title="Usuwa definicję – historia i zaimportowane dane zostają" onClick={() => setDeleting(r)}>Usuń</Button>
        </RowActions>
      ),
    },
  ];
  return (
    <section className="ui-card">
      <div className="adm__head">
        <h2>Definicje źródeł</h2>
        <span className="ui-grow" />
        <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
        <Button variant="primary" onClick={() => setEditing(NEW_DEFINITION)}>Nowa definicja</Button>
      </div>
      <SaveMessage result={after.message} />
      <DataTable label="Definicje źródeł" columns={columns} rows={data.definitions} rowKey={(r) => r.definitionId} onRowClick={edit} />
      {editing && (
        <DefinitionDialog data={data} initial={editing} onClose={() => setEditing(null)} onDone={(r) => { setEditing(null); after.done(r); }} />
      )}
      {history && <DefinitionHistory row={history} onClose={() => setHistory(null)} />}
      {deleting && (
        <ConfirmDelete title={`Usunąć definicję ${deleting.code}?`} onClose={() => setDeleting(null)}
          onConfirm={() => bridge().call('Admin.DeleteDefinition', { definitionId: deleting.definitionId, version: deleting.version })}
          onDone={(r) => { setDeleting(null); after.done(r); }}>
          <p>Usunąć definicję {deleting.code} (prefiks {deleting.prefix})? Pliki o tym prefiksie nie będą importowane; historia i zaimportowane dane zostają.</p>
        </ConfirmDelete>
      )}
    </section>
  );
}

/** Okno definicji źródła – także z okna „Uzupełnij parametry” przebiegu (onDone: zapisany kod – do zaznaczenia w źródłach programu). */
export function DefinitionDialog({ data, initial, onClose, onDone }: { data: AdminView; initial: DefinitionInput; onClose: () => void; onDone: (r: ConfigSaveResult, code: string) => void }) {
  const [form, setForm] = useState(initial);
  const action = useConfigAction((r) => onDone(r, form.code.trim()));
  const set = (patch: Partial<DefinitionInput>) => setForm((f) => ({ ...f, ...patch }));
  const parsers = [
    { value: '', label: 'brak – tylko wersja pliku (bez danych)' },
    ...data.parsers.map((p) => ({ value: p.code, label: `${p.code} – ${p.name}${p.active ? '' : ' (nieaktywny)'}` })),
  ];
  if (form.parser && !parsers.some((p) => p.value === form.parser)) parsers.push({ value: form.parser, label: `${form.parser} (brak parsera)` });
  return (
    <Modal open title={form.definitionId == null ? 'Nowa definicja źródła' : `Zmiana definicji ${initial.code} (wersja ${initial.version})`} onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Anuluj</Button>
          <Button variant="primary" busy={action.busy} onClick={() => void action.run(() => bridge().call('Admin.SaveDefinition', form))}>Zapisz definicję</Button>
        </>
      }>
      <div className="adm-dialog">
        {form.definitionId == null && <p className="muted">Kod, prefiks nazwy pliku i parser (układ kolumn pilnuje parser).</p>}
        <label className="adm-field"><span>Kod źródła</span><input className="ui-input mono" value={form.code} autoFocus onChange={(e) => set({ code: e.target.value })} /></label>
        <label className="adm-field">
          <span>Prefiks pliku</span><input className="ui-input mono" value={form.prefix} onChange={(e) => set({ prefix: e.target.value })} />
          <small className="muted">Początek nazwy pliku, np. ACTUALS_ (wszystkie ACTUALS_…) albo ACTUALS_PAF; wygrywa najdłuższy pasujący prefiks.</small>
        </label>
        <label className="adm-field"><span>Typ raportu</span><input className="ui-input" value={form.reportType} onChange={(e) => set({ reportType: e.target.value })} /></label>
        <label className="adm-field">
          <span>Parser</span>
          <select className="ui-input" value={form.parser} onChange={(e) => set({ parser: e.target.value })}>
            {parsers.map((p) => <option key={p.value} value={p.value}>{p.label}</option>)}
          </select>
          <small className="muted">Parser pilnuje układu kolumn pliku, typów i pól wymaganych (widok Parsery); „brak” – tylko wersja pliku, bez danych.</small>
        </label>
        <label className="adm-check"><input type="checkbox" checked={form.active} onChange={(e) => set({ active: e.target.checked })} /> Aktywna</label>
        <SaveMessage result={action.result} />
      </div>
    </Modal>
  );
}

function DefinitionHistory({ row, onClose }: { row: SourceDefinition; onClose: () => void }) {
  const q = useBridgeQuery('Admin.DefinitionHistory', { id: row.definitionId });
  return (
    <Modal open wide title={`Historia definicji ${row.code}`} onClose={onClose} footer={<Button onClick={onClose}>Zamknij</Button>}>
      {q.loading && <LoadingIndicator label="Wczytywanie historii…" />}
      {q.error && <Alert tone="error" title="Nie udało się wczytać historii definicji">{q.error.message}</Alert>}
      {q.data && (
        <div className="adm-scroll">
          <table className="adm-table">
            <thead><tr><th>Wersja</th><th>Zapisano</th><th>Kto</th><th>Zamknięta</th><th>Prefiks</th><th>Parser</th><th>Aktywna</th></tr></thead>
            <tbody>
              {q.data.map((r) => (
                <tr key={r.id}>
                  <td className="num">{r.version}</td><td>{formatDateTime(r.recordedAt)}</td><td>{r.recordedBy}</td>
                  <td>{r.supersededAt ? `${formatDateTime(r.supersededAt)} · ${r.supersededBy ?? ''}` : ''}</td><td className="mono">{r.prefix}</td><td>{r.parser || '–'}</td><td>{yesNo(r.active)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}

const NEW_LOCATION: LocationInput = { locationId: null, version: null, name: '', path: '', active: true };

function LocationsView({ data, reload }: ViewProps) {
  const [editing, setEditing] = useState<LocationInput | null>(null);
  const [deleting, setDeleting] = useState<SourceLocation | null>(null);
  const after = useDone(reload);
  const edit = (r: SourceLocation) => setEditing({ locationId: r.locationId, version: r.version, name: r.name, path: r.path, active: r.active });
  const columns: Column<SourceLocation>[] = [
    { key: 'name', header: 'Nazwa', sortValue: (r) => r.name },
    { key: 'path', header: 'Ścieżka', render: (r) => <span className="mono">{r.path}</span>, sortValue: (r) => r.path, wrap: true },
    { key: 'active', header: 'Aktywna', render: (r) => yesNo(r.active) },
    { key: 'at', header: 'Zmieniono', render: (r) => formatDateTime(r.recordedAt), sortValue: (r) => r.recordedAt },
    {
      key: 'actions', header: '', align: 'right', render: (r) => (
        <RowActions>
          <Button size="sm" variant="ghost" onClick={() => edit(r)}>Zmień</Button>
          <Button size="sm" variant="ghost" title="Usuwa lokalizację – import przestaje czytać ten folder; historia zostaje" onClick={() => setDeleting(r)}>Usuń</Button>
        </RowActions>
      ),
    },
  ];
  return (
    <section className="ui-card">
      <div className="adm__head">
        <h2>Lokalizacje RABIT</h2>
        <span className="ui-grow" />
        <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
        <Button variant="primary" onClick={() => setEditing(NEW_LOCATION)}>Nowa lokalizacja</Button>
      </div>
      <SaveMessage result={after.message} />
      <DataTable label="Lokalizacje RABIT" columns={columns} rows={data.locations} rowKey={(r) => r.locationId} onRowClick={edit} />
      {editing && <LocationDialog initial={editing} onClose={() => setEditing(null)} onDone={(r) => { setEditing(null); after.done(r); }} />}
      {deleting && (
        <ConfirmDelete title={`Usunąć lokalizację ${deleting.name}?`} onClose={() => setDeleting(null)}
          onConfirm={() => bridge().call('Admin.DeleteLocation', { id: deleting.locationId, version: deleting.version })}
          onDone={(r) => { setDeleting(null); after.done(r); }}>
          <p>Usunąć lokalizację {deleting.name} ({deleting.path})? Import przestanie czytać ten folder; historia i zaimportowane pliki zostają.</p>
        </ConfirmDelete>
      )}
    </section>
  );
}

function LocationDialog({ initial, onClose, onDone }: { initial: LocationInput; onClose: () => void; onDone: (r: ConfigSaveResult) => void }) {
  const [form, setForm] = useState(initial);
  const action = useConfigAction(onDone);
  const set = (patch: Partial<LocationInput>) => setForm((f) => ({ ...f, ...patch }));
  return (
    <Modal open title={form.locationId == null ? 'Nowa lokalizacja' : `Zmiana lokalizacji ${initial.name}`} onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>Anuluj</Button>
          <Button variant="primary" busy={action.busy} onClick={() => void action.run(() => bridge().call('Admin.SaveLocation', form))}>Zapisz lokalizację</Button>
        </>
      }>
      <div className="adm-dialog">
        <label className="adm-field"><span>Nazwa</span><input className="ui-input" value={form.name} autoFocus onChange={(e) => set({ name: e.target.value })} /></label>
        <label className="adm-field">
          <span>Ścieżka</span>
          <input className="ui-input mono" value={form.path} onChange={(e) => set({ path: e.target.value })} />
          <small className="muted">Ścieżka WebDAV (\\host@SSL\DavWWWRoot\sites\…) albo link do folderu SharePoint z przeglądarki – zostanie zamieniony na ścieżkę WebDAV.</small>
        </label>
        <label className="adm-check"><input type="checkbox" checked={form.active} onChange={(e) => set({ active: e.target.checked })} /> Aktywna</label>
        <SaveMessage result={action.result} />
      </div>
    </Modal>
  );
}
