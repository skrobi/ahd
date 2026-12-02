import { useMemo, useState } from 'react';
import { Alert, Button, Modal, SearchInput } from '../../../ui/components';
import { Icon } from '../../../ui/icons';
import { normalizeText } from '../../../ui/table';
import { plural } from '../../dashboard/dashboard';
import { flatten, subtreeKeys, type Tree } from '../objectives/tree';

/** „Przenieś do…”: węzeł docelowy z wyszukiwaniem (poza przenoszonymi i ich potomkami) albo najwyższy poziom. */
export function MoveDialog({ open, tree, keys, onClose, onMove }: { open: boolean; tree: Tree; keys: number[]; onClose: () => void; onMove: (parentKey: number | null) => void }) {
  const [query, setQuery] = useState('');
  const blocked = useMemo(() => {
    const set = new Set<number>();
    for (const k of keys) for (const s of subtreeKeys(tree, k)) set.add(s);
    return set;
  }, [tree, keys]);
  const targets = useMemo(() => {
    const words = normalizeText(query);
    return flatten(tree).filter(({ node }) => !blocked.has(node.key) && (!words || normalizeText(`${node.name} ${node.wbsElement ?? ''} ${node.legacyWbs ?? ''}`).includes(words)));
  }, [tree, blocked, query]);
  return (
    <Modal open={open} title={`Przenieś ${plural(keys.length, 'węzeł', 'węzły', 'węzłów')} do…`} onClose={onClose} wide>
      <div className="ui-stack" style={{ gap: 10 }}>
        <SearchInput value={query} onChange={setQuery} placeholder="Szukaj węzła docelowego: nazwa, element CES, P1S" />
        <ul className="st-targets">
          {!query && (
            <li>
              <button type="button" onClick={() => onMove(null)}>
                <Icon name="layers" /> <strong>Najwyższy poziom</strong>
              </button>
            </li>
          )}
          {targets.slice(0, 400).map(({ node, depth }) => (
            <li key={node.key}>
              <button type="button" style={{ paddingLeft: 10 + depth * 16 }} onClick={() => onMove(node.key)}>
                <Icon name={node.isVirtual ? 'folder' : 'file'} /> {node.name}
                {!node.isVirtual && <span className="mono muted"> {node.wbsElement}</span>}
              </button>
            </li>
          ))}
          {targets.length > 400 && <li className="muted">… zawęź wyszukiwanie ({targets.length} węzłów)</li>}
        </ul>
        <p className="muted" style={{ margin: 0 }}>Zaznaczone trafią na koniec elementów wybranego węzła (w kolejności drzewa). Dokładne miejsce – przeciągnij wiersz.</p>
      </div>
    </Modal>
  );
}

export function ElementDialog({ open, tree, onClose, onAdd }: { open: boolean; tree: Tree; onClose: () => void; onAdd: (f: { wbsElement: string; name: string; legacyWbs: string }) => void }) {
  const [wbs, setWbs] = useState('');
  const [name, setName] = useState('');
  const [p1s, setP1s] = useState('');
  const duplicate = wbs.trim() !== '' && tree.some((n) => n.wbsElement?.toUpperCase() === wbs.trim().toUpperCase());
  const close = () => {
    setWbs('');
    setName('');
    setP1s('');
    onClose();
  };
  return (
    <Modal
      open={open}
      title="Nowy element CES"
      onClose={close}
      footer={
        <>
          <Button onClick={close}>Anuluj</Button>
          <Button variant="primary" disabled={!wbs.trim() || !name.trim() || duplicate} onClick={() => { onAdd({ wbsElement: wbs.trim(), name: name.trim(), legacyWbs: p1s.trim() }); close(); }}>
            Dodaj
          </Button>
        </>
      }
    >
      <div className="ui-stack" style={{ gap: 10 }}>
        <label className="st-field"><span>Element CES (WBS element)</span><input className="ui-input mono" value={wbs} onChange={(e) => setWbs(e.target.value)} autoFocus /></label>
        {duplicate && <Alert tone="error">Ten element CES już jest w nakładce.</Alert>}
        <label className="st-field"><span>Nazwa</span><input className="ui-input" value={name} onChange={(e) => setName(e.target.value)} /></label>
        <label className="st-field"><span>Legacy Element (P1S) – opcjonalnie</span><input className="ui-input mono" value={p1s} onChange={(e) => setP1s(e.target.value)} /></label>
        <p className="muted" style={{ margin: 0 }}>Element trafi pod zaznaczony węzeł wirtualny, obok zaznaczonego elementu albo na najwyższy poziom.</p>
      </div>
    </Modal>
  );
}
