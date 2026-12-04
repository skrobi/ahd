import { useEffect, useMemo, useRef, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { DictionaryAction, DictionaryIssue, DictionaryPreview, DictionaryTable, HistoryItem, SaveResult } from '../../bridge/contracts/dictionaries';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, LoadingIndicator, Modal, SearchInput, useNotify } from '../../ui/components';
import { formatDateTime } from '../../ui/format';
import { DictionaryGrid, type CellInput } from './DictionaryGrid';
import { HrPicker } from './HrPicker';
import type { AdminView } from '../../bridge/contracts/administration';
import { DefinitionDialog, NEW_DEFINITION } from '../administration/AdministrationScreen';
import { hasUnsavedFormulas } from './formulas/FormulasView';
import { navigate } from '../../router/router';
import {
  addRow, dropDraft, fromTable, getDraft, hasChanges, issueRows, pending, putDraft, removeRows, saveRows, setCells, undo, visibleRows, type Draft, type DraftRow, type Sort,
} from './model';

type Props = {
  /** Kod programu (słowniki programu); null – słowniki globalne. */
  project: string | null;
  dictionary: string;
  actions: DictionaryAction[];
  /** Filtr tabeli na start („Popraw w aplikacji”). */
  initialFilter?: string | null;
  /** Zapisano słownik (liczby wierszy, ostatnia zmiana na liście). */
  onSaved: () => void;
  /** Zmienił się stan niezapisanych zmian (kropka na liście słowników). */
  onDirty: () => void;
};

type SaveState = { result: SaveResult; keys: string[] } | null;

/**
 * Edytor jednego słownika (ekran Słowniki, zakładki „Słowniki programu” i „Konfiguracja” ekranu programu): tabela jak arkusz, zapis
 * z walidacją C# („Zapisz mimo ostrzeżeń”), wymiana przez Excel z podglądem różnic, historia wiersza, akcje szczególne słownika.
 * Niezapisane zmiany zostają przy przejściu do innego słownika / zakładki (model.ts – wersje robocze).
 */
export function DictionaryEditor({ project, dictionary, actions, initialFilter, onSaved, onDirty }: Props) {
  const scope = project ? { project } : {};
  const query = useBridgeQuery('Dictionaries.Get', { dictionary, ...scope });
  const { notify, notifyError } = useNotify();
  const [table, setTable] = useState<DictionaryTable | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [search, setSearch] = useState(initialFilter ?? '');
  const [sort, setSort] = useState<Sort>(null);
  const [onlyProblems, setOnlyProblems] = useState(false);
  const [selection, setSelection] = useState<string[]>([]);
  const [saveState, setSaveState] = useState<SaveState>(null);
  const [preview, setPreview] = useState<DictionaryPreview | null>(null);
  const [history, setHistory] = useState<{ row: DraftRow; items: HistoryItem[] | null } | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [notice, setNotice] = useState('');
  const [focus, setFocus] = useState<{ key: string; seq: number } | null>(null);
  const [confirmDiscard, setConfirmDiscard] = useState(false);
  const [hrOpen, setHrOpen] = useState(false);
  // „Nowe źródło…” (Źródła danych programu): okno definicji z Administracji; null – zamknięte.
  const [newSource, setNewSource] = useState<AdminView | null>(null);
  const focusSeq = useRef(0);

  // Tabela z serwera; wersja robocza (niezapisane zmiany) – ma pierwszeństwo, gdy jest.
  useEffect(() => {
    if (!query.data) return;
    setTable(query.data);
    setDraft(getDraft(project, dictionary) ?? fromTable(query.data));
  }, [query.data]); // eslint-disable-line react-hooks/exhaustive-deps

  const update = (next: Draft | ((d: Draft) => Draft)) =>
    setDraft((current) => {
      if (!current) return current;
      const value = typeof next === 'function' ? next(current) : next;
      putDraft(value);
      return value;
    });
  useEffect(() => onDirty(), [draft !== null && hasChanges(draft)]); // eslint-disable-line react-hooks/exhaustive-deps

  const loaded = (t: DictionaryTable) => {
    dropDraft(project, dictionary);
    setTable(t);
    setDraft(fromTable(t));
    setSaveState(null);
    onDirty();
  };

  const columns = table?.columns ?? [];
  const lookups = table?.lookups ?? {};
  const rows = useMemo(() => (draft ? visibleRows(draft, columns, lookups, search, sort, onlyProblems) : []), [draft, columns, lookups, search, sort, onlyProblems]);
  const rowIssues = useMemo(() => (saveState ? issueRows(saveState.result.issues, saveState.keys) : new Map<string, DictionaryIssue[]>()), [saveState]);
  const counts = draft ? pending(draft) : { added: 0, changed: 0, removed: 0 };
  const dirty = counts.added + counts.changed + counts.removed > 0;
  const cellProblems = useMemo(() => {
    const all = draft?.rows.flatMap((r) => r.problems) ?? [];
    return { errors: all.filter((p) => p.level === 'error').length, warnings: all.filter((p) => p.level === 'warning').length };
  }, [draft]);

  const run = async <T,>(label: string, action: () => Promise<T>): Promise<T | undefined> => {
    setBusy(label);
    try {
      return await action();
    } catch (error) {
      notifyError(`${label} – nie udało się`, error);
      return undefined;
    } finally {
      setBusy(null);
    }
  };

  // ---------- komórki ----------
  const onInput = async (cells: CellInput[]) => {
    const results = await run('Sprawdzanie wpisu', () =>
      bridge().call('Dictionaries.CheckCells', { dictionary, ...scope, cells: cells.map((c) => ({ column: c.column, text: c.text })) }),
    );
    if (!results) return;
    update((current) => {
      // Wklejenie za ostatni wiersz – nowe wiersze na końcu słownika.
      let d = current;
      const appended: string[] = [];
      const count = Math.max(0, ...cells.map((c) => (c.key === null ? (c.append ?? 0) + 1 : 0)));
      for (let i = 0; i < count; i++) {
        const next = addRow(d, columns.length);
        d = next.draft;
        appended.push(next.key);
      }
      const changes = cells.map((c, i) => {
        const r = results[i]!;
        return { key: c.key ?? appended[c.append ?? 0]!, column: c.column, value: r.value, problem: r.level ? { column: c.column, level: r.level, message: r.message ?? '' } : null };
      });
      if (!count) return setCells(d, changes);
      // Dopisanie wierszy i wklejenie – jeden krok cofania (stan sprzed dopisania).
      return { ...setCells(d, changes), undo: [...current.undo, { rows: current.rows, removed: current.removed }] };
    });
    const bad = results.filter((r) => r.level === 'error').length;
    setNotice(bad ? `${bad} ${bad === 1 ? 'komórka ma' : 'komórek ma'} błąd – opis w podpowiedzi komórki.` : '');
  };

  const onAddRow = (after?: string) => {
    if (!draft) return;
    const { draft: next, key } = addRow(draft, columns.length, after);
    update(next);
    // Nowy wiersz widoczny mimo filtra / sortowania – czyszczenie widoku.
    setSearch('');
    setSort(null);
    setOnlyProblems(false);
    setFocus({ key, seq: ++focusSeq.current });
  };

  const onRemoveRows = (keys: string[]) => {
    if (!draft || keys.length === 0) return;
    const result = removeRows(draft, keys);
    update(result.draft);
    setNotice(
      [result.removed && `Usunięto ${result.removed} wierszy (do zapisu).`, result.inherited && `${result.inherited} pozycji słownika globalnego zostaje – usunąć je można w słowniku globalnym.`]
        .filter(Boolean)
        .join(' '),
    );
  };

  // ---------- zapis ----------
  const save = async (confirmWarnings: boolean) => {
    if (!draft) return;
    const payload = saveRows(draft);
    const result = await run('Zapis słownika', () => bridge().call('Dictionaries.Save', { dictionary, ...scope, rows: payload.rows, removed: payload.removed, confirmWarnings }));
    if (!result) return;
    if ((result.status === 'saved' || result.status === 'noChanges') && result.table) {
      loaded(result.table);
      notify({ tone: 'ok', title: result.message || 'Zapisano słownik' });
      if (result.status === 'saved') onSaved();
      return;
    }
    setSaveState({ result, keys: payload.keys });
    const first = result.issues.find((i) => i.row !== null);
    if (first) setFocus({ key: payload.keys[first.row!]!, seq: ++focusSeq.current });
  };

  const discard = () => {
    setConfirmDiscard(false);
    dropDraft(project, dictionary);
    if (table) setDraft(fromTable(table));
    setSaveState(null);
    onDirty();
    query.reload();
  };

  // ---------- Excel, HR, ACTUALS ----------
  const exportFile = async () => {
    const result = await run('Pobieranie do Excela', () => bridge().call('Dictionaries.Export', { dictionary, ...scope }));
    if (result) notify({ tone: result.done ? 'ok' : 'info', title: result.message });
  };
  const showPreview = (p: DictionaryPreview | undefined) => {
    if (!p) return;
    if (!p.read) notify({ tone: 'info', title: p.message });
    else setPreview(p);
  };
  const readFile = async () => showPreview(await run('Wczytanie z Excela', () => bridge().call('Dictionaries.ReadFile', { dictionary, ...scope }, { timeoutMs: 600_000 })));
  const fromActuals = async () => showPreview(await run('Uzupełnianie z ACTUALS', () => bridge().call('Dictionaries.FillFromActuals', { dictionary }, { timeoutMs: 300_000 })));
  const addPersons = async (usrids: string[]) => {
    setHrOpen(false);
    showPreview(await run('Dodawanie z HR', () => bridge().call('Dictionaries.AddPersons', { usrids })));
  };
  const openNewSource = async () => {
    const view = await run('Definicje źródeł', () => bridge().call('Admin.Get', undefined));
    if (view) setNewSource(view);
  };
  /** Definicja zapisana (Admin.SaveDefinition): lista wyboru na nowo, nowe źródło dopisane do słownika (do zapisu z pozostałymi zmianami). */
  const sourceAdded = async (code: string) => {
    setNewSource(null);
    const fresh = await run('Odświeżenie listy źródeł', () => bridge().call('Dictionaries.Get', { dictionary, ...scope }));
    if (!fresh) return;
    setTable(fresh);
    const column = fresh.columns.findIndex((c) => c.lookup === dictionary);
    if (!code || column < 0) return;
    const value = fresh.lookups[dictionary]?.find((o) => o.value.toLowerCase() === code.toLowerCase())?.value ?? code;
    update((d) => {
      if (d.rows.some((r) => (r.cells[column] ?? '').toLowerCase() === value.toLowerCase())) return d;
      const next = addRow(d, fresh.columns.length);
      return { ...setCells(next.draft, [{ key: next.key, column, value, problem: null }]), undo: [...d.undo, { rows: d.rows, removed: d.removed }] };
    });
    setNotice(`Definicja ${value} zapisana i dopisana do źródeł programu – zapisz słownik.`);
  };
  const applyPreview = async () => {
    if (!preview?.token) return;
    const token = preview.token;
    const result = await run('Zapis z podglądu', () => bridge().call('Dictionaries.ApplyFile', { token }));
    setPreview(null);
    if (!result) return;
    if (result.table) {
      loaded(result.table);
      notify({ tone: 'ok', title: result.message || 'Zapisano słownik' });
      onSaved();
    } else setSaveState({ result, keys: [] });
  };
  const closePreview = () => {
    if (preview?.token) void bridge().call('Dictionaries.DiscardFile', { token: preview.token }).catch(() => undefined);
    setPreview(null);
  };
  const openHistory = async (row: DraftRow) => {
    if (row.rowId === null || row.inherited) {
      setNotice(row.inherited ? 'Historia pozycji globalnej – w słowniku globalnym (ekran Słowniki).' : 'Nowy wiersz – historii jeszcze nie ma.');
      return;
    }
    setHistory({ row, items: null });
    const items = await run('Historia wiersza', () => bridge().call('Dictionaries.History', { dictionary, ...scope, rowId: row.rowId! }));
    setHistory(items ? { row, items } : null);
  };
  const selectedRow = selection.length === 1 ? draft?.rows.find((r) => r.key === selection[0]) : undefined;

  if (query.error && !table)
    return (
      <Alert tone="error" title="Nie udało się wczytać słownika" action={<Button onClick={query.reload}>Ponów</Button>}>
        {query.error.message}
      </Alert>
    );
  if (!table || !draft) return <LoadingIndicator label="Wczytywanie słownika…" />;

  const issues = saveState?.result.issues ?? [];
  return (
    <div className="de">
      <div className="de-toolbar">
        <div className="de-toolbar__group">
          <Button variant="primary" icon="check" onClick={() => void save(false)} busy={busy === 'Zapis słownika'} disabled={!!busy || !dirty} title="Zapis z walidacją (Ctrl+S)">
            Zapisz
          </Button>
          <Button icon="x" onClick={() => setConfirmDiscard(true)} disabled={!!busy || !dirty} title="Wraca do wersji zapisanej w bazie">
            Odrzuć zmiany
          </Button>
          <Button icon="refresh" onClick={query.reload} disabled={!!busy || dirty} busy={query.loading} title={dirty ? 'Najpierw zapisz albo odrzuć zmiany' : 'Ponowny odczyt słownika z bazy'} />
        </div>
        <div className="de-toolbar__group">
          <Button size="sm" onClick={() => onAddRow(selection[selection.length - 1])} disabled={!!busy} title="Nowy wiersz pod zaznaczonym (Insert)">
            + Wiersz
          </Button>
          <Button size="sm" onClick={() => onRemoveRows(selection)} disabled={!!busy || selection.length === 0} title="Usuń wiersze zaznaczenia (Ctrl+−)">
            − Usuń
          </Button>
          <Button size="sm" icon="back" onClick={() => update(undo)} disabled={!!busy || draft.undo.length === 0} title="Cofnij (Ctrl+Z)">
            Cofnij
          </Button>
          <Button size="sm" icon="history" onClick={() => selectedRow && void openHistory(selectedRow)} disabled={!selectedRow} title="Wersje zaznaczonego wiersza (Ctrl+H, dwuklik numeru wiersza)">
            Historia
          </Button>
        </div>
        <div className="de-toolbar__group">
          <Button size="sm" icon="download" onClick={() => void exportFile()} disabled={!!busy} title={project ? 'Wszystkie słowniki programu w jednym skoroszycie' : 'Słownik do pliku Excel'}>
            Pobierz do Excela
          </Button>
          <Button size="sm" icon="file" onClick={() => void readFile()} disabled={!!busy || dirty} title={dirty ? 'Najpierw zapisz albo odrzuć zmiany' : 'Zastąpienie zawartości słownika plikiem – najpierw podgląd różnic'}>
            Wczytaj z Excela
          </Button>
        </div>
        {actions.length > 0 && (
          <div className="de-toolbar__group">
            {actions.includes('hr') && (
              <Button size="sm" onClick={() => setHrOpen(true)} disabled={!!busy || dirty} title={dirty ? 'Najpierw zapisz albo odrzuć zmiany' : 'Wyszukanie osób w HR (PZLHRPROD) i dodanie do słownika'}>
                Dodaj z HR
              </Button>
            )}
            {actions.includes('actuals') && (
              <Button size="sm" onClick={() => void fromActuals()} disabled={!!busy || dirty} title={dirty ? 'Najpierw zapisz albo odrzuć zmiany' : 'Elementy kosztowe z ACTUALS, których nie ma w słowniku'}>
                Uzupełnij z ACTUALS
              </Button>
            )}
            {actions.includes('source') && (
              <Button size="sm" onClick={() => void openNewSource()} disabled={!!busy} title="Nowa definicja źródła (jak w Administracji: kod, prefiks plików, typ raportu, parser) – dopisana do źródeł programu">
                + Nowe źródło…
              </Button>
            )}
            {actions.includes('formulas') && (
              <Button size="sm" icon="grid" onClick={() => navigate('/dictionaries/formulas')} disabled={!!busy} title="Macierz formuł narzutów: grupy × kategorie, formuły z klocków">
                Formuły narzutów{hasUnsavedFormulas() && <span className="dw-item__dot" title="Niezapisane zmiany formuł" />}
              </Button>
            )}
          </div>
        )}
        <span className="ui-grow" />
        <SearchInput value={search} onChange={setSearch} placeholder="Filtruj wiersze…" />
        <label className="de-check">
          <input type="checkbox" checked={onlyProblems} onChange={(e) => setOnlyProblems(e.target.checked)} />
          tylko z problemami / zmienione
        </label>
      </div>

      {table.description && <p className="muted de-description">{table.description}</p>}

      {saveState && saveState.result.status !== 'saved' && saveState.result.status !== 'noChanges' && (
        <Alert
          tone={saveState.result.status === 'needsConfirmation' ? 'warning' : 'error'}
          title={saveState.result.message}
          action={
            <div className="de-alert-actions">
              {saveState.result.status === 'needsConfirmation' && (
                <Button variant="primary" onClick={() => void save(true)} busy={busy === 'Zapis słownika'}>
                  Zapisz mimo ostrzeżeń
                </Button>
              )}
              <Button variant="ghost" onClick={() => setSaveState(null)}>
                Zamknij
              </Button>
            </div>
          }
        >
          <IssueList issues={issues} onGo={(i) => i.row !== null && setFocus({ key: saveState.keys[i.row]!, seq: ++focusSeq.current })} />
        </Alert>
      )}

      <div className="de-status" onKeyDown={(e) => e.ctrlKey && e.key.toLowerCase() === 's' && e.preventDefault()}>
        <span>
          {rows.length === draft.rows.length ? `${draft.rows.length} wierszy` : `${rows.length} z ${draft.rows.length} wierszy`}
        </span>
        {dirty && (
          <span className="de-warn">
            niezapisane: {[counts.added && `+${counts.added} nowe`, counts.changed && `~${counts.changed} zmienione`, counts.removed && `−${counts.removed} usunięte`].filter(Boolean).join(', ')}
          </span>
        )}
        {cellProblems.errors > 0 && <span className="de-crit">{cellProblems.errors} błędów w komórkach</span>}
        {cellProblems.warnings > 0 && <span className="de-warn">{cellProblems.warnings} ostrzeżeń</span>}
        <span className="de-status__notice" title={notice}>
          {busy ? `${busy}…` : notice}
        </span>
        <span className="muted">odczyt {formatDateTime(table.readAt)}</span>
      </div>

      <div
        className="de-grid"
        onKeyDown={(e) => {
          if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
            e.preventDefault();
            if (dirty && !busy) void save(false);
          }
        }}
      >
        <DictionaryGrid
          dictionary={dictionary}
          columns={columns}
          lookups={lookups}
          rows={rows}
          sort={sort}
          onSort={setSort}
          rowIssues={rowIssues}
          onInput={(cells) => void onInput(cells)}
          onAddRow={onAddRow}
          onRemoveRows={onRemoveRows}
          onUndo={() => update(undo)}
          onHistory={(row) => void openHistory(row)}
          onNotice={setNotice}
          onSelection={setSelection}
          focus={focus}
          disabled={!!busy && busy !== 'Sprawdzanie wpisu'}
        />
        {draft.rows.length === 0 && (
          <div className="de-empty muted">
            Słownik jest pusty – dodaj wiersz (Insert, „+ Wiersz”), wklej z Excela albo wczytaj plik.
          </div>
        )}
      </div>

      <Modal
        open={preview !== null}
        title={`Podgląd zmian – ${table.name}${preview?.source ? ` (${preview.source})` : ''}`}
        onClose={closePreview}
        wide
        footer={
          <>
            <Button onClick={closePreview}>Anuluj</Button>
            <Button variant="primary" onClick={() => void applyPreview()} disabled={!preview?.token} busy={busy === 'Zapis z podglądu'}
              title={preview?.hasErrors ? 'Plik ma błędy – popraw i wczytaj ponownie' : !preview?.hasChanges ? 'Brak zmian do zapisania' : undefined}>
              Zapisz zmiany
            </Button>
          </>
        }
      >
        {preview && <PreviewBody preview={preview} />}
      </Modal>

      <Modal open={history !== null} title="Historia wiersza" onClose={() => setHistory(null)} wide>
        {history?.items === null ? (
          <LoadingIndicator label="Wczytywanie historii…" />
        ) : history?.items.length === 0 ? (
          <p className="muted">Brak zapisanych wersji.</p>
        ) : (
          <table className="de-history">
            <thead>
              <tr><th>Kiedy</th><th>Kto</th><th>Wartości</th><th>Uwagi</th></tr>
            </thead>
            <tbody>
              {history?.items?.map((h, i) => (
                <tr key={i}><td className="nowrap">{h.when}</td><td className="nowrap">{h.who}</td><td>{h.values}</td><td className="muted">{h.note}</td></tr>
              ))}
            </tbody>
          </table>
        )}
      </Modal>

      <Modal
        open={confirmDiscard}
        title="Odrzucić niezapisane zmiany?"
        onClose={() => setConfirmDiscard(false)}
        footer={
          <>
            <Button onClick={() => setConfirmDiscard(false)}>Zostaw</Button>
            <Button variant="danger" onClick={discard}>Odrzuć zmiany</Button>
          </>
        }
      >
        Słownik „{table.name}” wróci do wersji zapisanej w bazie ({[counts.added && `${counts.added} nowych`, counts.changed && `${counts.changed} zmienionych`, counts.removed && `${counts.removed} usuniętych`].filter(Boolean).join(', ')} wierszy przepadnie).
      </Modal>

      {newSource && <DefinitionDialog data={newSource} initial={NEW_DEFINITION} onClose={() => setNewSource(null)} onDone={(_, code) => void sourceAdded(code)} />}
      {hrOpen && <HrPicker onClose={() => setHrOpen(false)} onAdd={(ids) => void addPersons(ids)} />}
    </div>
  );
}

function IssueList({ issues, onGo }: { issues: DictionaryIssue[]; onGo: (issue: DictionaryIssue) => void }) {
  const shown = issues.slice(0, 50);
  return (
    <ul className="de-issues">
      {shown.map((issue, i) => (
        <li key={i} className={`is-${issue.level}`}>
          {issue.row !== null ? (
            <button type="button" onClick={() => onGo(issue)} title="Pokaż wiersz">
              {issue.message}
            </button>
          ) : (
            <span>{issue.message}</span>
          )}
        </li>
      ))}
      {issues.length > shown.length && <li className="muted">… i {issues.length - shown.length} kolejnych</li>}
    </ul>
  );
}

function PreviewBody({ preview }: { preview: DictionaryPreview }) {
  return (
    <div className="ui-stack de-preview">
      <p>{preview.message}</p>
      <div className="de-preview__counts">
        <span className="is-added">+{preview.added} nowe</span>
        <span className="is-changed">~{preview.changed} zmienione</span>
        <span className="is-removed">−{preview.removed} usunięte</span>
      </div>
      {preview.issueCount > 0 && (
        <Alert tone={preview.hasErrors ? 'error' : 'warning'} title={preview.hasErrors ? 'Plik ma błędy – nie można zapisać' : 'Ostrzeżenia – zapis jest możliwy'}>
          <IssueList issues={preview.issues} onGo={() => undefined} />
          {preview.issueCount > preview.issues.length && <p className="muted">Pokazano {preview.issues.length} z {preview.issueCount} problemów.</p>}
        </Alert>
      )}
      {preview.lines.length > 0 && (
        <pre className="de-preview__lines">
          {preview.lines.map((line, i) => (
            <div key={i} className={line.startsWith('+') ? 'is-added' : line.startsWith('−') || line.startsWith('-') ? 'is-removed' : 'is-changed'}>
              {line}
            </div>
          ))}
        </pre>
      )}
      {!preview.hasChanges && <p className="muted">Zawartość pliku jest taka sama jak słownik – nie ma czego zapisać.</p>}
    </div>
  );
}
