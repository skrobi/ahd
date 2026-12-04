import { useEffect, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import { useBridgeEvent } from '../../../bridge/hooks';
import { navigate } from '../../../router/router';
import type { P1sNode, P1sTree } from '../../../bridge/contracts/dictionaries';
import { Alert, Button, LoadingIndicator, PageHeader, SearchInput } from '../../../ui/components';
import { Icon } from '../../../ui/icons';
import '../formulas/formulas.css';

/**
 * „Struktura P1S (PZLPROD)” (ekran Słowniki, trasa /dictionaries/p1s) – jak podgląd WPF: drzewo LOG.WBS Z_KAT_ZBIORCZA → Z_KATEGORIA →
 * Z_OPIS → PROJORG → elementy, tylko do odczytu (nieaktywne / usunięte – wyszarzone, kursywą); szukanie po kodzie i opisie (od 2 znaków,
 * pierwsze 200 trafień); „Odśwież” – ponowny odczyt z PZLPROD.
 */
export function P1sView() {
  const [tree, setTree] = useState<P1sTree | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [search, setSearch] = useState('');
  const [matches, setMatches] = useState<string[]>([]);

  const load = async (refresh: boolean) => {
    setLoading(true);
    setError(null);
    try {
      setTree(await bridge().call('P1s.Get', { refresh }, { timeoutMs: 300_000 }));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  };
  useEffect(() => void load(false), []);
  // „Popraw w aplikacji” – słownik z filtrem na liście słowników (zgłoszenie czeka na odbiór: Dictionaries.TakeOpen).
  useBridgeEvent('Dictionaries.Open', () => navigate('/dictionaries'));

  useEffect(() => {
    const text = search.trim();
    if (text.length < 2) {
      setMatches([]);
      return;
    }
    const controller = new AbortController();
    const timer = setTimeout(() => {
      bridge().call('P1s.Search', { text }, { signal: controller.signal }).then(setMatches).catch(() => undefined);
    }, 200);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [search, tree]);

  return (
    <div className="ui-page p1s">
      <PageHeader
        back={{ to: '/dictionaries', label: 'Słowniki' }}
        title="Struktura P1S (PZLPROD)"
        subtitle="Drzewo LOG.WBS – tylko do odczytu; elementy nieaktywne i usunięte wyszarzone."
        actions={<Button icon="refresh" onClick={() => void load(true)} busy={loading && !!tree}>Odśwież</Button>}
      />
      <div className="de-toolbar">
        <SearchInput value={search} onChange={setSearch} placeholder="Szukaj – kod albo opis elementu (od 2 znaków)" />
        {tree && <span className={tree.available ? 'muted' : 'de-warn'}>{tree.message}</span>}
      </div>
      {error && <Alert tone="error" title="Nie udało się wczytać struktury P1S" action={<Button onClick={() => void load(false)}>Ponów</Button>}>{error}</Alert>}
      {!tree && loading && <LoadingIndicator label="Wczytywanie struktury P1S (PZLPROD)…" />}
      {matches.length > 0 && (
        <ul className="p1s-matches" aria-label="Znalezione elementy">
          {matches.map((m) => <li key={m}>{m}</li>)}
        </ul>
      )}
      {tree && tree.tree.length > 0 && (
        <ul className="p1s-tree" role="tree">
          {tree.tree.map((n, i) => <Node key={`${i}-${n.title}`} node={n} />)}
        </ul>
      )}
    </div>
  );
}

function Node({ node }: { node: P1sNode }) {
  const [open, setOpen] = useState(false);
  const leaf = node.children.length === 0;
  return (
    <li role="treeitem" aria-expanded={leaf ? undefined : open}>
      <button type="button" className={`p1s-node${node.greyed ? ' is-greyed' : ''}`} onClick={() => !leaf && setOpen(!open)} disabled={leaf}>
        <span className="p1s-toggle">{leaf ? '' : <Icon name={open ? 'down' : 'next'} />}</span>
        {node.title}
      </button>
      {open && (
        <ul role="group">
          {node.children.map((c, i) => <Node key={`${i}-${c.title}`} node={c} />)}
        </ul>
      )}
    </li>
  );
}
