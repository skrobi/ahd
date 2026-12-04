import { useEffect, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { AdminView } from '../../../bridge/contracts/administration';
import type { DictionaryIssue, DictionaryTable, SaveResult } from '../../../bridge/contracts/dictionaries';
import type { LookupOption } from '../../../bridge/contracts/structure';
import { Alert, Button, LoadingIndicator, Modal } from '../../../ui/components';
import { DefinitionDialog, NEW_DEFINITION } from '../../administration/AdministrationScreen';
import { SETTINGS, SOURCES, missing, programParams, settingsSave, sourcesSave } from './programParams';

type Tables = { sources: DictionaryTable; settings: DictionaryTable };

/**
 * Okno „Uzupełnij parametry” etapu Weryfikacja programu: źródła danych i zestaw walutowy ACTUALS → słowniki programu „Źródła danych”
 * i „Parametry programu” (Dictionaries.Save – ta sama walidacja, ostrzeżenia do potwierdzenia i historia co w zakładce Konfiguracja).
 * Po zapisie onSaved – etap sprawdzany ponownie.
 */
export function ProgramParamsDialog({
  code,
  currencySets,
  open,
  onClose,
  onSaved,
}: {
  code: string;
  currencySets: LookupOption[];
  open: boolean;
  onClose: () => void;
  onSaved: () => void;
}) {
  const [tables, setTables] = useState<Tables | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [amount, setAmount] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ title: string; result: SaveResult } | null>(null);
  // Nowa definicja źródła (okno z Administracji – ta sama walidacja i zapis Admin.SaveDefinition); null – nie dodajemy.
  const [adding, setAdding] = useState<AdminView | null>(null);

  useEffect(() => {
    if (!open) return;
    let live = true;
    setTables(null);
    setError(null);
    setResult(null);
    Promise.all([
      bridge().call('Dictionaries.Get', { dictionary: SOURCES, project: code }),
      bridge().call('Dictionaries.Get', { dictionary: SETTINGS, project: code }),
    ]).then(
      ([sources, settings]) => {
        if (!live) return;
        const p = programParams(sources, settings, []);
        setTables({ sources, settings });
        setSelected(p.selected);
        setAmount(p.amount);
      },
      (e: unknown) => live && setError(e instanceof Error ? e.message : String(e)),
    );
    return () => {
      live = false;
    };
  }, [open, code]);

  const params = tables ? programParams(tables.sources, tables.settings, currencySets) : null;
  // Zaznaczone w oknie, a spoza listy aktywnych definicji (np. definicja zapisana jako nieaktywna) – widoczne, by można je odznaczyć.
  const options = params
    ? [...params.sources, ...selected.filter((s) => !params.sources.some((o) => o.value.toLowerCase() === s.toLowerCase())).map((s) => ({ value: s, label: `${s} (brak aktywnej definicji)` }))]
    : [];
  const todo = missing(selected, amount, currencySets);
  const confirm = result?.result.status === 'needsConfirmation';

  const save = async () => {
    if (!tables || !amount) return;
    setBusy(true);
    setResult(null);
    try {
      const steps = [
        { title: 'Źródła danych', dictionary: SOURCES, ...sourcesSave(tables.sources, selected) },
        { title: 'Parametry programu', dictionary: SETTINGS, ...settingsSave(tables.settings, amount) },
      ];
      for (const s of steps) {
        const r = await bridge().call('Dictionaries.Save', {
          dictionary: s.dictionary,
          project: code,
          rows: s.rows,
          removed: s.removed,
          confirmWarnings: confirm,
        });
        if (r.status !== 'saved' && r.status !== 'noChanges') {
          setResult({ title: s.title, result: r });
          // Zapisany już słownik – stan z bazy (nowe wersje wierszy) do następnej próby.
          const [sources, settings] = await Promise.all([
            bridge().call('Dictionaries.Get', { dictionary: SOURCES, project: code }),
            bridge().call('Dictionaries.Get', { dictionary: SETTINGS, project: code }),
          ]);
          setTables({ sources, settings });
          return;
        }
      }
      onSaved();
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  const addSource = async () => {
    try {
      setAdding(await bridge().call('Admin.Get', undefined));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    }
  };
  const added = async (source: string) => {
    setAdding(null);
    try {
      // Lista aktywnych definicji na nowo (z nową definicją); nowe źródło od razu zaznaczone.
      const sources = await bridge().call('Dictionaries.Get', { dictionary: SOURCES, project: code });
      setTables((t) => (t ? { ...t, sources } : t));
      // Kod jak w definicji (zapis może zmienić wielkość liter).
      const value = sources.lookups[SOURCES]?.find((o) => o.value.toLowerCase() === source.toLowerCase())?.value ?? source;
      if (source) setSelected((s) => (s.some((v) => v.toLowerCase() === value.toLowerCase()) ? s : [...s, value]));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    }
  };

  const toggle = (value: string) => setSelected((s) => (s.includes(value) ? s.filter((v) => v !== value) : [...s, value]));

  return (
    <>
      <Modal
        open={open && !adding}
        title="Uzupełnij parametry programu"
        onClose={onClose}
        footer={
          <>
            <Button onClick={onClose} disabled={busy}>
              Anuluj
            </Button>
            <Button
              variant="primary"
              icon="check"
              busy={busy}
              disabled={!params || todo.length > 0}
              onClick={() => void save()}
              title={todo.length > 0 ? `Brakuje: ${todo.join('; ')}` : undefined}
            >
              {confirm ? 'Zapisz mimo ostrzeżeń i sprawdź ponownie' : 'Zapisz i sprawdź ponownie'}
            </Button>
          </>
        }
      >
        <div className="ui-stack run-params">
          <p className="muted">
            Zapiszę wybór w słownikach programu (zakładka Konfiguracja: „Źródła danych”, „Parametry programu”) – z historią zmian – i sprawdzę etap jeszcze raz.
          </p>
          {error && (
            <Alert tone="error" title="Nie udało się">
              {error}
            </Alert>
          )}
          {!params && !error && <LoadingIndicator label="Wczytywanie słowników programu…" />}
          {params && (
            <>
              <fieldset>
                <legend>Źródła danych – pliki importowane w przebiegu (prefiks definicji)</legend>
                {options.length === 0 ? (
                  <Alert tone="warning">Brak aktywnych definicji źródeł – dodaj nową poniżej.</Alert>
                ) : (
                  options.map((o) => (
                    <label key={o.value} className="run-params__choice">
                      <input type="checkbox" checked={selected.some((s) => s.toLowerCase() === o.value.toLowerCase())} onChange={() => toggle(o.value)} />{' '}
                      {o.label}
                    </label>
                  ))
                )}
                <Button
                  variant="ghost"
                  size="sm"
                  onClick={() => void addSource()}
                  title="Nowa definicja źródła (Administracja) – kod, prefiks plików, typ raportu, parser; widoczna też w innych programach"
                >
                  + Nowe źródło…
                </Button>
              </fieldset>
              <fieldset>
                <legend>Zestaw walutowy ACTUALS (Pole kwoty ACTUALS)</legend>
                {currencySets.map((o) => (
                  <label key={o.value} className="run-params__choice">
                    <input type="radio" name="run-params-amount" checked={amount === o.value} onChange={() => setAmount(o.value)} /> {o.label}
                  </label>
                ))}
              </fieldset>
            </>
          )}
          {result && <SaveIssues title={result.title} result={result.result} />}
        </div>
      </Modal>
      {adding && <DefinitionDialog data={adding} initial={NEW_DEFINITION} onClose={() => setAdding(null)} onDone={(_, source) => void added(source)} />}
    </>
  );
}

function SaveIssues({ title, result }: { title: string; result: SaveResult }) {
  const tone = result.status === 'needsConfirmation' ? 'warning' : 'error';
  return (
    <Alert tone={tone} title={`${title}: ${result.message}`}>
      {result.issues.length > 0 && (
        <ul>
          {result.issues.map((i: DictionaryIssue, n) => (
            <li key={n}>
              {i.element ? `${i.element}: ` : ''}
              {i.message}
            </li>
          ))}
        </ul>
      )}
    </Alert>
  );
}
