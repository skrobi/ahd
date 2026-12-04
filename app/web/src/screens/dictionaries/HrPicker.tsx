import { useEffect, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { PersonSearchResult } from '../../bridge/contracts/dictionaries';
import { Alert, Button, LoadingIndicator, Modal, SearchInput } from '../../ui/components';

/**
 * „Dodaj z HR” (słownik Osoby): wyszukanie w PZLHRPROD (jak PersonPickerWindow WPF), wybór kilku osób; po „Dodaj” – podgląd zmian
 * słownika (Dictionaries.AddPersons) do zatwierdzenia w edytorze.
 */
export function HrPicker({ onClose, onAdd }: { onClose: () => void; onAdd: (usrids: string[]) => void }) {
  const [text, setText] = useState('');
  const [result, setResult] = useState<PersonSearchResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [picked, setPicked] = useState<Set<string>>(new Set());

  // Wyszukiwanie po chwili bez pisania; od 2 znaków.
  useEffect(() => {
    const term = text.trim();
    if (term.length < 2) {
      setResult(null);
      return;
    }
    const controller = new AbortController();
    const timer = setTimeout(() => {
      setLoading(true);
      setError(null);
      bridge()
        .call('Dictionaries.SearchPersons', { text: term }, { signal: controller.signal })
        .then(setResult)
        .catch((e: unknown) => !controller.signal.aborted && setError(e instanceof Error ? e.message : String(e)))
        .finally(() => !controller.signal.aborted && setLoading(false));
    }, 300);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [text]);

  const toggle = (usrid: string) =>
    setPicked((current) => {
      const next = new Set(current);
      if (next.has(usrid)) next.delete(usrid);
      else next.add(usrid);
      return next;
    });

  return (
    <Modal
      open
      title="Dodaj osoby z HR"
      onClose={onClose}
      wide
      footer={
        <>
          <Button onClick={onClose}>Anuluj</Button>
          <Button variant="primary" disabled={picked.size === 0} onClick={() => onAdd([...picked])}>
            Dodaj ({picked.size})
          </Button>
        </>
      }
    >
      <div className="ui-stack">
        <SearchInput value={text} onChange={setText} placeholder="Nazwisko, USRID, numer kadrowy, e-mail…" label="Szukaj w HR" />
        {error && <Alert tone="error" title="Nie udało się wyszukać">{error}</Alert>}
        {result && !result.available && <Alert tone="warning" title="HR niedostępny">{result.message}</Alert>}
        {loading && <LoadingIndicator label="Wyszukiwanie w HR…" />}
        {!loading && result?.available && result.persons.length === 0 && <p className="muted">Nikogo nie znaleziono.</p>}
        {text.trim().length < 2 && <p className="muted">Wpisz co najmniej 2 znaki.</p>}
        {result?.available && result.persons.length > 0 && (
          <ul className="de-persons">
            {result.persons.map((p) => (
              <li key={p.usrid} className={p.blocked ? 'is-blocked' : undefined}>
                <label title={p.blocked ?? undefined}>
                  <input type="checkbox" disabled={!!p.blocked} checked={picked.has(p.usrid)} onChange={() => toggle(p.usrid)} />
                  <span className="de-persons__name">{p.name}</span>
                  <span className="muted">{p.details}</span>
                  {p.blocked && <span className="de-persons__blocked">{p.blocked}</span>}
                </label>
              </li>
            ))}
          </ul>
        )}
      </div>
    </Modal>
  );
}
