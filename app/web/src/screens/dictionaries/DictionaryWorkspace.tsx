import { useEffect, useState, type ReactNode } from 'react';
import type { DictionaryGroup } from '../../bridge/contracts/dictionaries';
import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, EmptyState, LoadingIndicator } from '../../ui/components';
import { DictionaryEditor } from './DictionaryEditor';
import { unsavedDictionaries } from './model';
import './dictionaries.css';

// Ostatnio wybrany słownik w zakresie (program / globalne) – powrót z formuł, P1S, innej zakładki.
const lastSelected = new Map<string, string>();

/** Słownik do otwarcia z filtrem („Popraw w aplikacji”); seq – kolejne żądanie (ten sam słownik otwierany ponownie). */
export type OpenRequest = { dictionary: string; filter: string | null; seq: number };

// „Popraw w aplikacji” z zakładki Przebieg: słownik z filtrem czeka na wejście na zakładkę / ekran (klucz – kod programu, '' – globalne).
const pending = new Map<string, OpenRequest>();
let pendingSeq = 0;
export const requestDictionaryOpen = (project: string | null, dictionary: string, filter: string | null) =>
  void pending.set(project ?? '', { dictionary, filter, seq: --pendingSeq });
const takePending = (project: string | null) => {
  const request = pending.get(project ?? '') ?? null;
  pending.delete(project ?? '');
  return request;
};

type Props = {
  /** Kod programu; null – słowniki globalne. */
  project: string | null;
  groups: DictionaryGroup[];
  open?: OpenRequest | null;
  /** Treść pod edytorem (np. definicje źródeł na zakładce Konfiguracja). */
  footer?: ReactNode;
};

/**
 * Lista słowników (liczba wierszy, ostatnia zmiana, kropka – niezapisane zmiany) i edytor wybranego – jak lewa lista i tabela
 * dotychczasowych ekranów WPF (Słowniki, zakładki „Słowniki programu” i „Konfiguracja”).
 */
export function DictionaryWorkspace({ project, groups, open: requested, footer }: Props) {
  const [queued] = useState(() => takePending(project));
  const open = requested ?? queued;
  const list = useBridgeQuery('Dictionaries.List', project ? { project } : {});
  const items = (list.data ?? []).filter((d) => groups.includes(d.group));
  const [selected, setSelectedState] = useState<string | null>(() => lastSelected.get(project ?? '') ?? null);
  const setSelected = (code: string) => {
    lastSelected.set(project ?? '', code);
    setSelectedState(code);
  };
  const [unsaved, setUnsaved] = useState<string[]>(() => unsavedDictionaries(project));
  const current = items.find((d) => d.code === selected) ?? items[0];

  useEffect(() => {
    if (open && items.some((d) => d.code === open.dictionary)) setSelected(open.dictionary);
  }, [open?.seq, list.data]); // eslint-disable-line react-hooks/exhaustive-deps

  if (list.error && !list.data)
    return (
      <Alert tone="error" title="Nie udało się wczytać listy słowników" action={<Button onClick={list.reload}>Ponów</Button>}>
        {list.error.message}
      </Alert>
    );
  if (!list.data) return <LoadingIndicator label="Wczytywanie słowników…" />;
  if (!current) return <EmptyState icon="book" title="Brak słowników" />;

  const filter = open && open.dictionary === current.code ? open.filter : null;
  return (
    <div className="dw">
      <nav className="dw-list" aria-label="Słowniki">
        {items.map((d) => (
          <button
            key={d.code}
            type="button"
            className={`dw-item${d.code === current.code ? ' is-active' : ''}`}
            aria-current={d.code === current.code || undefined}
            onClick={() => setSelected(d.code)}
            title={d.description}
          >
            <span className="dw-item__name">
              {d.name}
              {unsaved.includes(d.code) && <span className="dw-item__dot" title="Niezapisane zmiany" />}
            </span>
            <span className="dw-item__meta muted">
              {d.rows.toLocaleString('pl-PL')} {d.rows === 1 ? 'wiersz' : 'wierszy'}
              {d.lastChange ? ` · ${d.lastChange}` : ''}
            </span>
          </button>
        ))}
      </nav>
      <div className="dw-main">
        <DictionaryEditor
          key={`${current.code}|${filter !== null ? open!.seq : ''}`}
          project={project}
          dictionary={current.code}
          actions={current.actions}
          initialFilter={filter}
          onSaved={list.reload}
          onDirty={() => setUnsaved(unsavedDictionaries(project))}
        />
        {footer}
      </div>
    </div>
  );
}
