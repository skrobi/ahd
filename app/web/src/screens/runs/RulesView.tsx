import { useEffect, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { RunRuleInput, RunRuleTestView, RunRuleView, RunSaveResult, RunTemplatesView } from '../../bridge/contracts/runTemplates';
import { Button, DataTable, Modal, SearchInput, StatusBadge, useNotify, type Column } from '../../ui/components';
import { ConfirmDelete, RowActions, SaveMessage, useConfigAction, useDone, yesNo } from '../administration/SaveMessage';
import { nextName } from './steps';

type RuleDraft = { original: string | null; rule: RunRuleInput };

const STARTERS = 'Reguły startowe aplikacji – obowiązują, dopóki ich nie zapiszesz; zapis dowolnej reguły zapisuje wszystkie do słownika (potem można je zmieniać).';

const input = (r: RunRuleView): RunRuleInput =>
  ({ name: r.name, level: r.level, isActive: r.isActive, sql: r.sql, resultTemplate: r.resultTemplate, description: r.description });

/** Reguły walidacji: lista z wyszukiwaniem (nazwa albo tabela); nowa, zmiana, kopia i usunięcie w osobnych oknach. */
export function RulesView({ data, reload }: { data: RunTemplatesView; reload: () => void }) {
  const [search, setSearch] = useState('');
  const [editing, setEditing] = useState<RuleDraft | null>(null);
  const [deleting, setDeleting] = useState<RunRuleView | null>(null);
  const after = useDone(reload);
  const names = data.rules.map((r) => r.name);
  const term = search.trim().toLowerCase();
  const rows = data.rules.filter((r) => !term || r.name.toLowerCase().includes(term) || r.tables.some((t) => t.toLowerCase().includes(term)));
  const usedIn = (name: string) =>
    data.templates.filter((t) => t.steps.some((s) => s.rules.some((r) => r.toLowerCase() === name.toLowerCase()))).map((t) => t.code);

  const columns: Column<RunRuleView>[] = [
    {
      key: 'name', header: 'Nazwa', wrap: true, sortValue: (r) => r.name, render: (r) => (
        <>
          <strong>{r.name}</strong>
          {r.error && <> <StatusBadge tone="error" label="zapytanie niedozwolone" /></>}
        </>
      ),
    },
    { key: 'level', header: 'Poziom', sortValue: (r) => r.level, render: (r) => <span className="runs-level">{r.level}</span> },
    { key: 'active', header: 'Aktywna', render: (r) => (r.isActive ? yesNo(true) : <StatusBadge tone="warning" label="wyłączona" />) },
    { key: 'tables', header: 'Dane', wrap: true, render: (r) => <span className="mono">{r.tables.join(', ')}</span> },
    { key: 'used', header: 'W szablonach', wrap: true, render: (r) => usedIn(r.name).join(', ') || '–' },
    {
      key: 'actions', header: '', align: 'right', render: (r) => (
        <RowActions>
          <Button size="sm" variant="ghost" onClick={() => setEditing({ original: r.name, rule: input(r) })}>Zmień</Button>
          <Button size="sm" variant="ghost" onClick={() => setEditing({ original: null, rule: { ...input(r), name: nextName(`${r.name.trim()} – kopia`, names) } })}>Kopiuj</Button>
          <Button size="sm" variant="ghost" title="Usuwa regułę (historia zostaje); reguły zaznaczonej w szablonach nie można usunąć" onClick={() => setDeleting(r)}>Usuń</Button>
        </RowActions>
      ),
    },
  ];

  return (
    <section className="ui-card">
      <div className="adm__head">
        <h2>Reguły walidacji ({data.rules.length})</h2>
        <span className="ui-grow" />
        <SearchInput value={search} onChange={setSearch} placeholder="Szukaj reguły: nazwa albo tabela (np. ev)" label="Szukaj reguły" />
        <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
        <Button variant="primary" title="Nowa reguła walidacji"
          onClick={() => setEditing({ original: null, rule: { name: nextName('Nowa reguła', names), level: 'WARNING', isActive: true, sql: data.newRuleSql, resultTemplate: '', description: '' } })}>
          Nowa reguła
        </Button>
      </div>
      <p className="muted runs-hint">Każdy wiersz zwrócony przez zapytanie to jedna nieprawidłowość (brak wierszy – OK). Poziom: ERROR zatrzymuje przebieg, WARNING – bramka etapu, INFO – informacja.</p>
      {data.rulesAreStarters && <p className="runs-warn">{STARTERS}</p>}
      <SaveMessage result={after.message} />
      <DataTable columns={columns} rows={rows} rowKey={(r) => r.name} label="Reguły walidacji"
        onRowClick={(r) => setEditing({ original: r.name, rule: input(r) })}
        empty={<p className="muted">{term ? `Brak reguł dla „${search}”.` : 'Brak reguł walidacji.'}</p>} />
      {editing && (
        <RuleEditor key={editing.original ?? editing.rule.name} draft={editing} data={data} onClose={() => setEditing(null)}
          onDone={(r) => {
            setEditing(null);
            after.done(r);
          }} />
      )}
      {deleting && (
        <ConfirmDelete title={`Usunąć regułę „${deleting.name}”?`} onClose={() => setDeleting(null)}
          onConfirm={() => bridge().call('RunRules.Delete', { name: deleting.name })}
          onDone={(r) => {
            setDeleting(null);
            after.done(r);
          }}>
          <p>Reguła zniknie z reguł walidacji; historia zostaje.</p>
          {usedIn(deleting.name).length > 0 && (
            <p className="runs-warn">Reguła jest zaznaczona w szablonach: {usedIn(deleting.name).join(', ')} – najpierw odznacz ją w etapach.</p>
          )}
        </ConfirmDelete>
      )}
    </section>
  );
}

/** Edytor reguły w oknie: pola, zapytanie z kontrolą na bieżąco (RunRules.Check), podpowiedź danych i test na programie. */
function RuleEditor({ draft, data, onClose, onDone }: { draft: RuleDraft; data: RunTemplatesView; onClose: () => void; onDone: (r: RunSaveResult) => void }) {
  const { notifyError } = useNotify();
  const [rule, setRule] = useState(draft.rule);
  const [check, setCheck] = useState<{ error: string; tables: string[] } | null>(null);
  const [project, setProject] = useState(data.projects[0]?.code ?? '');
  const [test, setTest] = useState<RunRuleTestView | null>(null);
  const [testing, setTesting] = useState(false);
  const [confirmClose, setConfirmClose] = useState(false);
  const action = useConfigAction(onDone);
  const dirty = draft.original === null || JSON.stringify(rule) !== JSON.stringify(draft.rule);
  const changed = JSON.stringify(rule) !== JSON.stringify(draft.rule);
  const set = (patch: Partial<RunRuleInput>) => setRule((r) => ({ ...r, ...patch }));

  useEffect(() => {
    let live = true;
    const timer = setTimeout(() => {
      bridge().call('RunRules.Check', rule).then((c) => live && setCheck(c), () => undefined);
    }, 300);
    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [rule]);

  const close = () => (changed ? setConfirmClose(true) : onClose());
  const runTest = async () => {
    setTesting(true);
    try {
      setTest(await bridge().call('RunRules.Test', { rule, project }, { timeoutMs: 180_000 }));
    } catch (error) {
      notifyError('Test nieudany', error);
    } finally {
      setTesting(false);
    }
  };

  return (
    <Modal open wide title={draft.original === null ? 'Nowa reguła walidacji' : `Reguła „${draft.original}”`} onClose={close}
      footer={
        <>
          <Button variant="ghost" onClick={close}>Anuluj</Button>
          <Button variant="primary" busy={action.busy} disabled={!dirty && !data.rulesAreStarters}
            onClick={() => void action.run(() => bridge().call('RunRules.Save', { original: draft.original, rule }))}>
            Zapisz regułę
          </Button>
        </>
      }>
      <div className="adm-dialog runs-editor">
        {draft.original === null && <p className="muted">Nowa reguła – wpisz zapytanie, przetestuj na programie i zapisz.</p>}
        {data.rulesAreStarters && <p className="runs-warn">{STARTERS}</p>}
        <div className="adm-grid">
          <label className="adm-field">
            <span>Nazwa</span>
            <input className="ui-input" value={rule.name} onChange={(e) => set({ name: e.target.value })}
              title="Nazwa reguły – wiersz macierzy wyników; szablony wskazują regułę po nazwie" />
          </label>
          <label className="adm-field">
            <span>Poziom</span>
            <select className="ui-input" value={rule.level} onChange={(e) => set({ level: e.target.value })}
              title="Poziom każdego zwróconego wiersza: ERROR zatrzymuje przebieg, WARNING – bramka etapu, INFO – informacja">
              {data.levels.map((l) => <option key={l}>{l}</option>)}
            </select>
          </label>
          <label className="adm-check" title="Wyłączona reguła nie jest wykonywana w przebiegu (zostaje zaznaczona w szablonach)">
            <input type="checkbox" checked={rule.isActive} onChange={(e) => set({ isActive: e.target.checked })} /> Aktywna
          </label>
        </div>
        <label className="adm-field">
          <span>Opis (dla analityka)</span>
          <input className="ui-input" value={rule.description} onChange={(e) => set({ description: e.target.value })} />
        </label>
        <div className="runs-sql">
          <label className="adm-field">
            <span>Zapytanie SQL – każdy zwrócony wiersz to jedna nieprawidłowość (brak wierszy – OK)</span>
            <textarea className="ui-input mono" rows={14} spellCheck={false} value={rule.sql} onChange={(e) => set({ sql: e.target.value })} />
            {check?.error ? <span className="runs-error">{check.error}</span>
              : check && <span className="muted">Dane: {check.tables.length ? check.tables.join(', ') : 'brak tabel uruchomienia'}</span>}
          </label>
          <aside className="runs-tables" aria-label="Dostępne dane">
            {data.ruleTables.map((t) => (
              <div key={t.name}>
                <strong className="mono">{t.name}</strong>
                <p className="muted">{t.description}</p>
                {t.columns.map((c) => <div key={c} className="mono runs-col">{c}</div>)}
              </div>
            ))}
          </aside>
        </div>
        <label className="adm-field">
          <span>Opis wyniku (opcjonalny – kolumny zapytania w {'{ }'}, np. {'{ElementWBS}'}: saldo {'{Saldo}'}; puste – kolumny i wartości)</span>
          <input className="ui-input" value={rule.resultTemplate} onChange={(e) => set({ resultTemplate: e.target.value })} />
        </label>
        <div className="runs-row">
          <label className="adm-field">
            <span>Testuj na programie</span>
            <select className="ui-input" value={project} onChange={(e) => setProject(e.target.value)}
              title="Ostatnie uruchomienie programu z przypiętymi danymi i poprzednie jak w przebiegu">
              {data.projects.map((p) => <option key={p.code} value={p.code}>{p.code} – {p.name}</option>)}
            </select>
          </label>
          <Button busy={testing} disabled={!project} title="Wykonuje zapytanie (także niezapisane) bez zapisu wyników – transakcja wycofywana" onClick={() => void runTest()}>
            Testuj
          </Button>
        </div>
        {test && <TestResult test={test} />}
        <SaveMessage result={action.result} />
      </div>
      {confirmClose && (
        <Modal open title="Odrzucić zmiany reguły?" onClose={() => setConfirmClose(false)}
          footer={
            <>
              <Button variant="ghost" onClick={() => setConfirmClose(false)}>Wróć do edycji</Button>
              <Button variant="danger" onClick={onClose}>Odrzuć zmiany</Button>
            </>
          }>
          <p>Masz niezapisane zmiany reguły „{rule.name}”.</p>
        </Modal>
      )}
    </Modal>
  );
}

function TestResult({ test }: { test: RunRuleTestView }) {
  return (
    <div className="runs-test">
      <p className="muted">{test.note}</p>
      {test.error ? <p className="runs-error">{test.error}</p>
        : test.rows.length === 0 ? <p>Brak wierszy – reguła nie zgłasza nieprawidłowości.</p>
        : (
          <div className="adm-scroll">
            <table className="adm-table" aria-label="Wynik testu reguły">
              <thead>
                <tr>
                  {test.columns.map((c) => <th key={c}>{c}</th>)}
                  <th>Opis wyniku</th>
                </tr>
              </thead>
              <tbody>
                {test.rows.map((row, i) => (
                  <tr key={i}>
                    {row.map((v, j) => <td key={j} className="mono">{v}</td>)}
                    <td>{test.descriptions[i]}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
    </div>
  );
}
