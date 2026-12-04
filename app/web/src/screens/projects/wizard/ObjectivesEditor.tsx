import { useMemo, useState, type DragEvent } from 'react';
import type { ObjectivesIssue, PoNode } from '../../../bridge/contracts/objectives';
import { Button, Menu, type MenuItem } from '../../../ui/components';
import { Icon } from '../../../ui/icons';
import { addNode, canMove, dropTarget, group, moveNodes, newKey, outdent, removeNodes, shift, subtreeKeys, updateNode, virtualNode, type DropPosition, type Tree } from '../objectives/tree';
import { ElementDialog, MoveDialog } from '../structure/dialogs';
import { clickSelection, treeSummary, visibleRows } from './wizard';
import { IssueList } from './IssueList';

type Props = {
  tree: Tree;
  onChange: (tree: Tree, status?: string) => void;
  mappingInfo: string;
  status: string;
  issues: ObjectivesIssue[];
  importing: boolean;
  onImport: () => void;
};

type Drag = { keys: number[]; over: DropPosition | null };

/**
 * Krok 2 kreatora – edytor Performance Objectives (jak PoEditorView WPF): wczytanie eksportu SAP, węzły wirtualne i elementy CES,
 * grupowanie, przesuwanie (↑ ↓ ⤒ ⤓ ⇤), usuwanie (dzieci poziom wyżej), zwijanie, zaznaczenie wielu (Ctrl / Shift), PPM, przeciąganie.
 * Nazwa, Element CES i P1S – edycja w tabeli; Performance Obligation – z eksportu SAP (tylko odczyt).
 */
export function ObjectivesEditor({ tree, onChange, mappingInfo, status, issues, importing, onImport }: Props) {
  const [collapsed, setCollapsed] = useState<Set<number>>(new Set());
  const [selected, setSelected] = useState<number[]>([]);
  const [anchor, setAnchor] = useState<number | null>(null);
  const [menu, setMenu] = useState<{ x: number; y: number } | null>(null);
  const [moving, setMoving] = useState(false);
  const [adding, setAdding] = useState(false);
  const [drag, setDrag] = useState<Drag | null>(null);
  const [focusKey, setFocusKey] = useState<number | null>(null);

  const rows = useMemo(() => visibleRows(tree, collapsed), [tree, collapsed]);
  const sel = selected.filter((k) => tree.some((n) => n.key === k));
  const first = tree.find((n) => n.key === sel[0]);
  const parentForNew = sel.length === 1 ? sel[0]! : null;

  const change = (next: Tree, message?: string, select?: number) => {
    onChange(next, message);
    if (select != null) {
      setSelected([select]);
      setAnchor(select);
      setFocusKey(select);
      // Nowy węzeł widoczny – przodkowie rozwinięci.
      const open = new Set(collapsed);
      for (let p = next.find((n) => n.key === select)?.parentKey ?? null; p != null; p = next.find((n) => n.key === p)?.parentKey ?? null) open.delete(p);
      setCollapsed(open);
    }
  };

  const addVirtual = () => {
    const key = newKey(tree);
    change(addNode(tree, virtualNode(key, parentForNew, 'Nowy węzeł')), 'Dodano węzeł wirtualny – wpisz nazwę.', key);
  };
  const addElement = (f: { wbsElement: string; name: string; legacyWbs: string }) => {
    const key = newKey(tree);
    const node: PoNode = { ...virtualNode(key, parentForNew, f.name), isVirtual: false, wbsElement: f.wbsElement, projectDefinition: f.wbsElement.split('.')[0] ?? null, legacyWbs: f.legacyWbs || null };
    change(addNode(tree, node), `Dodano element CES ${f.wbsElement}.`, key);
  };
  const doGroup = () => {
    const result = group(tree, sel, 'Nowy węzeł');
    if (result.groupKey == null) return;
    change(result.tree, `Zgrupowano ${sel.length} w nowym węźle – wpisz nazwę.`, result.groupKey);
  };
  const remove = () => {
    change(removeNodes(tree, sel), sel.length > 1 ? `Usunięto ${sel.length} węzłów – ich elementy przeszły poziom wyżej.` : 'Usunięto węzeł – jego elementy przeszły poziom wyżej.');
    setSelected([]);
  };
  const move = (direction: -1 | 1 | 'first' | 'last') => change(shift(tree, sel, direction));
  const moveTo = (parentKey: number | null) => {
    setMoving(false);
    if (!canMove(tree, sel, parentKey)) return onChange(tree, 'Nie można przenieść węzła pod samego siebie ani pod jego element.');
    const target = parentKey == null ? 'najwyższy poziom' : tree.find((n) => n.key === parentKey)?.name;
    change(moveNodes(tree, sel, parentKey, Number.MAX_SAFE_INTEGER), `Przeniesiono ${sel.length} do „${target}”.`);
  };
  const collapseAll = () => setCollapsed(new Set(tree.filter((n) => tree.some((c) => c.parentKey === n.key)).map((n) => n.key)));
  const toggle = (key: number) => {
    const next = new Set(collapsed);
    if (!next.delete(key)) next.add(key);
    setCollapsed(next);
  };
  const click = (e: React.MouseEvent, key: number) => {
    setSelected(clickSelection(rows, sel, anchor, key, e.ctrlKey || e.metaKey, e.shiftKey));
    if (!e.shiftKey) setAnchor(key);
  };

  // Przeciąganie: górna / dolna ćwiartka wiersza – przed / za, środek – do środka; pod tabelą – najwyższy poziom.
  const startDrag = (e: DragEvent, key: number) => {
    const keys = sel.includes(key) ? sel : [key];
    if (!sel.includes(key)) setSelected([key]);
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', String(key));
    setDrag({ keys, over: null });
  };
  const over = (e: DragEvent, key: number | null) => {
    if (!drag) return;
    let position: DropPosition = { kind: 'root-end' };
    if (key != null) {
      const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
      const y = (e.clientY - box.top) / box.height;
      position = { kind: y < 0.25 ? 'before' : y > 0.75 ? 'after' : 'inside', targetKey: key };
      const blocked = drag.keys.some((k) => subtreeKeys(tree, k).has(key));
      if (blocked) return setDrag({ ...drag, over: null });
    }
    e.preventDefault();
    if (JSON.stringify(position) !== JSON.stringify(drag.over)) setDrag({ ...drag, over: position });
  };
  const drop = (e: DragEvent) => {
    e.preventDefault();
    if (drag?.over) {
      const { parentKey, index } = dropTarget(tree, drag.keys, drag.over);
      if (canMove(tree, drag.keys, parentKey)) change(moveNodes(tree, drag.keys, parentKey, index), `Przeniesiono ${drag.keys.length}.`);
    }
    setDrag(null);
  };

  const none = sel.length === 0;
  const menuItems: MenuItem[] = [
    { label: sel.length > 1 ? `Przenieś do… (${sel.length})` : 'Przenieś do…', icon: 'layers', onSelect: () => setMoving(true) },
    { label: sel.length > 1 ? `Grupuj w nowy węzeł (${sel.length})` : 'Grupuj w nowy węzeł', icon: 'folder', onSelect: doGroup },
    { separator: true },
    { label: 'Wyżej', icon: 'up', onSelect: () => move(-1) },
    { label: 'Niżej', icon: 'down', onSelect: () => move(1) },
    { label: 'Na początek', onSelect: () => move('first') },
    { label: 'Na koniec', onSelect: () => move('last') },
    { label: 'Poziom wyżej', icon: 'back', disabled: first?.parentKey == null, onSelect: () => change(outdent(tree, sel)) },
    { separator: true },
    { label: 'Usuń (elementy poziom wyżej)', icon: 'x', danger: true, onSelect: remove },
    { separator: true },
    { label: 'Zwiń wszystko', onSelect: collapseAll },
    { label: 'Rozwiń wszystko', onSelect: () => setCollapsed(new Set()) },
  ];

  const selectionText =
    sel.length > 1
      ? `Zaznaczono ${sel.length} – prawy przycisk myszy: „Przenieś do” albo „Grupuj w nowy węzeł”.`
      : first
        ? `Zaznaczony: ${first.name}${first.isVirtual ? ' (węzeł wirtualny)' : ` (${first.wbsElement ?? ''})`} – nowe węzły trafią pod niego.`
        : 'Nic nie zaznaczono – nowe węzły trafią do korzenia.';
  const marker = (key: number) => (drag?.over && drag.over.kind !== 'root-end' && drag.over.targetKey === key ? ` is-drop-${drag.over.kind}` : '');

  return (
    <div className="ui-stack wz-po">
      <div className="ui-toolbar wz-po__toolbar">
        <Button variant="primary" icon="file" busy={importing} onClick={onImport}>Wczytaj Excel (eksport SAP)</Button>
        <Button icon="x" disabled={tree.length === 0} onClick={() => { change([], 'Wyczyszczono nakładkę.'); setSelected([]); }} title="Wyczyść nakładkę">Wyczyść</Button>
        <span className="wz-sep" />
        <Button icon="folder" onClick={addVirtual} title="Węzeł wirtualny pod zaznaczonym (bez zaznaczenia – najwyższy poziom)">+ węzeł wirtualny</Button>
        <Button icon="file" onClick={() => setAdding(true)} title="Element CES pod zaznaczonym (bez zaznaczenia – najwyższy poziom)">+ element CES</Button>
        <Button disabled={none} onClick={doGroup} title="Zaznaczone w nowy węzeł wirtualny">Grupuj</Button>
        <span className="wz-sep" />
        <Button disabled={none} onClick={() => move(-1)} title="Wyżej wśród rodzeństwa">↑</Button>
        <Button disabled={none} onClick={() => move(1)} title="Niżej wśród rodzeństwa">↓</Button>
        <Button disabled={none} onClick={() => move('first')} title="Na początek rodzeństwa">⤒</Button>
        <Button disabled={none} onClick={() => move('last')} title="Na koniec rodzeństwa">⤓</Button>
        <Button disabled={first?.parentKey == null} onClick={() => change(outdent(tree, sel))} title="Poziom wyżej – za węzeł nadrzędny">⇤</Button>
        <Button disabled={none} onClick={() => setMoving(true)} title="Przenieś zaznaczone pod wybrany węzeł">Przenieś do…</Button>
        <Button icon="x" disabled={none} onClick={remove} title="Usuń węzeł – jego elementy przechodzą poziom wyżej">Usuń</Button>
        <span className="wz-sep" />
        <Button icon="down" disabled={tree.length === 0} onClick={collapseAll} title="Zwiń wszystko">Zwiń</Button>
        <Button icon="next" disabled={collapsed.size === 0} onClick={() => setCollapsed(new Set())} title="Rozwiń wszystko">Rozwiń</Button>
        <span className="ui-grow" />
        <span className="muted">{treeSummary(tree)}</span>
      </div>
      {mappingInfo && <p className="muted wz-note">{mappingInfo}</p>}
      <div className="wz-po__selection">
        <span className="muted">{selectionText}</span>
        <Button size="sm" disabled={none} onClick={() => setSelected([])}>Odznacz</Button>
      </div>
      <div className="wz-po__grid" onDragEnd={() => setDrag(null)}>
        <table className="wz-table">
          <thead>
            <tr>
              <th>Nazwa</th>
              <th style={{ width: 170 }}>Element CES</th>
              <th style={{ width: 170 }}>P1S (Legacy WBS)</th>
              <th style={{ width: 200 }}>Performance Obligation</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(({ node, depth, childCount, collapsed: isCollapsed }) => (
              <tr
                key={node.key}
                className={`${sel.includes(node.key) ? 'is-selected' : ''}${marker(node.key)}`}
                onClick={(e) => click(e, node.key)}
                onContextMenu={(e) => {
                  e.preventDefault();
                  if (!sel.includes(node.key)) setSelected([node.key]);
                  setMenu({ x: e.clientX, y: e.clientY });
                }}
                onDragOver={(e) => over(e, node.key)}
                onDrop={drop}
              >
                <td>
                  <div className="wz-name" style={{ paddingLeft: depth * 18 }}>
                    <button type="button" className="wz-toggle" disabled={childCount === 0} onClick={(e) => { e.stopPropagation(); toggle(node.key); }}
                      aria-label={isCollapsed ? 'Rozwiń' : 'Zwiń'} title={childCount ? (isCollapsed ? 'Rozwiń' : 'Zwiń') : undefined}>
                      {childCount > 0 ? (isCollapsed ? '▸' : '▾') : ''}
                    </button>
                    <span className="wz-grip" draggable onDragStart={(e) => startDrag(e, node.key)} title="Przeciągnij, aby przenieść">⋮⋮</span>
                    {node.isVirtual && <span className="wz-chip">węzeł</span>}
                    <input className="wz-cell" value={node.name} aria-label="Nazwa" autoFocus={focusKey === node.key}
                      onFocus={(e) => { if (focusKey === node.key) { e.currentTarget.select(); setFocusKey(null); } }}
                      onChange={(e) => onChange(updateNode(tree, node.key, { name: e.target.value }))} />
                    {isCollapsed && <span className="muted">({childCount})</span>}
                  </div>
                </td>
                <td>
                  {!node.isVirtual && (
                    <input className="wz-cell mono" value={node.wbsElement ?? ''} aria-label="Element CES"
                      onChange={(e) => onChange(updateNode(tree, node.key, { wbsElement: e.target.value.toUpperCase() || null }))} />
                  )}
                </td>
                <td>
                  <input className="wz-cell mono" value={node.legacyWbs ?? ''} aria-label="P1S (Legacy WBS)"
                    onChange={(e) => onChange(updateNode(tree, node.key, { legacyWbs: e.target.value || null }))} />
                </td>
                <td className="muted">{node.performanceObligation}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <div className={`wz-po__root${drag?.over?.kind === 'root-end' ? ' is-over' : ''}`} onDragOver={(e) => over(e, null)} onDrop={drop}>
          {tree.length === 0 ? (
            <span>Nakładka pusta – wczytaj eksport struktury WBS z SAP albo dodaj węzły i elementy CES.</span>
          ) : (
            <span><Icon name="up" /> korzeń – upuść tutaj wiersz, aby przenieść go na najwyższy poziom</span>
          )}
        </div>
      </div>
      {status && <p className="wz-status">{status}</p>}
      <section>
        <h3 className="ui-section-title">Kontrola nakładki</h3>
        <IssueList issues={issues} empty="Bez uwag." />
      </section>
      {menu && sel.length > 0 && <Menu items={menuItems} x={menu.x} y={menu.y} onClose={() => setMenu(null)} label="Polecenia nakładki" />}
      <MoveDialog open={moving} tree={tree} keys={sel} onClose={() => setMoving(false)} onMove={moveTo} />
      <ElementDialog open={adding} tree={tree} onClose={() => setAdding(false)} onAdd={addElement} />
    </div>
  );
}
