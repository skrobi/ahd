import { useMemo, useState } from 'react';
import { Alert, Button, Modal, SearchInput } from '../../../ui/components';
import { Icon } from '../../../ui/icons';
import { normalizeText } from '../../../ui/table';
import { plural } from '../../dashboard/dashboard';
import type { LookupOption, StructureColumn, StructureFileSummary, StructureGroup } from '../../../bridge/contracts/structure';
import { KIND_CAMS } from './model';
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

const SHORTCUTS: Array<[string, string, boolean]> = [
  ['Strzałki, Tab, PgUp/PgDn, Ctrl+Home/End', 'ruch po komórkach; Shift – zaznaczenie zakresu', false],
  ['Ctrl+C', 'kopiuj zaznaczone komórki (TSV jak w Excelu)', false],
  ['Alt+→ / Alt+←', 'rozwiń / zwiń wiersz', false],
  ['PPM, klawisz menu, Shift+F10', 'menu poleceń wiersza', false],
  ['Esc', 'odznacz zakres (zostaje aktywna komórka)', false],
  ['Enter / F2 / pisanie', 'edycja komórki; spacja – WP', true],
  ['Ctrl+V, Delete, Ctrl+D', 'wklej z Excela, wyczyść, wypełnij w dół', true],
  ['Ctrl+Z / Ctrl+Y', 'cofnij / ponów (komórki i struktura)', true],
  ['Insert', 'nowy węzeł wirtualny za zaznaczonym', true],
  ['Ctrl+G / Ctrl+M', 'grupuj w nowy węzeł / przenieś do…', true],
  ['Alt+↑ / Alt+↓, Alt+Shift+←', 'wyżej / niżej wśród rodzeństwa, poziom wyżej', true],
  ['Ctrl+Delete', 'usuń węzeł (dzieci przechodzą poziom wyżej)', true],
  ['Przeciągnij ⋮⋮', 'przenieś węzeł: góra/dół wiersza – przed/za, środek – do środka, pod tabelą – najwyższy poziom', true],
];

/** „?” – skróty klawiszowe i opisy kolumn (jak okno pomocy dotychczasowego ekranu). */
export function HelpDialog({ open, columns, groups, onClose }: { open: boolean; columns: StructureColumn[]; groups: StructureGroup[]; onClose: () => void }) {
  return (
    <Modal open={open} title="Struktura programu – skróty i kolumny" onClose={onClose} wide footer={<Button onClick={onClose}>Zamknij</Button>}>
      <div className="ui-stack st-help" style={{ gap: 12 }}>
        <p style={{ margin: 0 }}>
          <strong>Podgląd</strong> – przeglądanie, wyszukiwanie, kopiowanie, „Zmiany ACWP” (dwuklik w kolumnie ACWP). <strong>Tryb edycji</strong> („Edytuj strukturę”) –
          zmiany komórek (WP, CAM, budżet, daty…) i drzewa czekają lokalnie (zmieniona komórka – żółta) – zapis jedną paczką: „Zapisz strukturę”. WP można zaznaczyć na każdym poziomie (także w węźle wirtualnym –
          numer wirtualny V-…); WP nadrzędny obejmuje poddrzewo, więc pod nim WP się nie zaznacza.
        </p>
        <ul className="st-help__notes">
          <li>Wklejanie: jedna skopiowana komórka wypełnia całe zaznaczenie; komórki tylko do odczytu są pomijane (komunikat podaje ich liczbę).</li>
          <li>CAM i Cost Category – wpisz fragment, lista podpowiedzi się zawęża; wartość spoza listy nie zostanie przyjęta.</li>
          <li>Podświetlenie komórki: czerwone – błąd zapisu (powód w podpowiedzi), żółte – zapis w toku; wiersz w paski – nowy element PSP z ACTUALS spoza nakładki (tryb edycji).</li>
          <li>Grupy kolumn: kliknij nazwę grupy nad kolumnami, aby ją zwinąć do pierwszej kolumny albo rozwinąć.</li>
          <li>Kolumny bez znaku ✎ – z danych (tylko do odczytu).</li>
        </ul>
        <table className="st-help__table">
          <tbody>
            {SHORTCUTS.map(([keys, text, edit]) => (
              <tr key={keys}>
                <td className="mono">{keys}</td>
                <td>{text}{edit && <span className="muted"> (tryb edycji)</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {groups.map((g) => (
          <section key={g.name}>
            <h3 className="st-help__group">{g.name}{g.collapsed && <span className="muted"> (domyślnie zwinięta)</span>}</h3>
            <p className="muted" style={{ margin: '0 0 4px' }}>{g.description}</p>
            <dl className="st-help__cols">
              {columns.filter((c) => c.group === g.name).map((c) => (
                <div key={c.key}>
                  <dt>{c.header}{c.editor && <span className="muted"> ✎</span>}</dt>
                  <dd>{c.description}</dd>
                </div>
              ))}
            </dl>
          </section>
        ))}
      </div>
    </Modal>
  );
}

/** Podsumowanie wczytanego pliku struktury (WP, CAM, kategoria, budżet) przed zapisem. */
export function StructureFileDialog({ summary, busy, onClose, onApply }: { summary: StructureFileSummary | null; busy: boolean; onClose: () => void; onApply: () => void }) {
  return (
    <Modal
      open={summary !== null}
      title={`Wczytać strukturę z pliku${summary?.fileName ? ` ${summary.fileName}` : ''}?`}
      onClose={onClose}
      footer={
        <>
          <Button onClick={onClose}>Anuluj</Button>
          <Button variant="primary" icon="check" busy={busy} disabled={!summary?.token} onClick={onApply}>Zapisz zmiany</Button>
        </>
      }
    >
      {summary && (
        <div className="ui-stack" style={{ gap: 10 }}>
          <p style={{ margin: 0 }}>
            {summary.message} Wiersze w pliku: {summary.fileRows}; nowe WP: {summary.newWps}, zmiany CAM: {summary.cams}, Cost Category: {summary.categories}, budżet / daty: {summary.budgets}.
          </p>
          {summary.problems.length > 0 && (
            <Alert tone="warning" title={`Uwagi (${summary.problems.length})`}>
              <ul className="st-problems">{summary.problems.slice(0, 50).map((p) => <li key={p}>{p}</li>)}</ul>
            </Alert>
          )}
          <p className="muted" style={{ margin: 0 }}>Zapis zmienia słownik „WP i CAM” oraz „Harmonogram i budżet” programu – jak edycja komórek.</p>
        </div>
      )}
    </Modal>
  );
}

/**
 * „CAM WP” (klik w komórkę CAM w trybie edycji): CAM główny i CAM estymujący każdy rodzaj kosztu (estymacja dzielona,
 * „WP i CAM”: CAM Hours, CAM Materials, CAM Other; puste – CAM główny). values – klucz kolumny → osoba.
 */
export function CamDialog({ wp, values, options, onClose, onSave }: {
  wp: string;
  values: Record<string, string>;
  options: LookupOption[];
  onClose: () => void;
  onSave: (values: Record<string, string>) => void;
}) {
  const [form, setForm] = useState(values);
  const select = (key: string, label: string, empty: string) => (
    <label key={key} className="st-field">
      <span>{label}</span>
      <select className="ui-input" value={form[key] ?? ''} onChange={(e) => setForm({ ...form, [key]: e.target.value })} autoFocus={key === 'Cam'}>
        <option value="">{empty}</option>
        {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
        {form[key] && !options.some((o) => o.value === form[key]) && <option value={form[key]}>{form[key]} (spoza słownika Osoby)</option>}
      </select>
    </label>
  );
  return (
    <Modal
      open
      title={`CAM WP – ${wp}`}
      onClose={onClose}
      footer={
        <>
          <Button onClick={onClose}>Anuluj</Button>
          <Button variant="primary" onClick={() => onSave(form)}>Zapisz</Button>
        </>
      }
    >
      <div className="ui-stack" style={{ gap: 10 }}>
        {select('Cam', 'CAM główny (WP, daty)', '— brak —')}
        {KIND_CAMS.map((k) => select(k.key, k.label, '— jak CAM główny —'))}
        <p className="muted" style={{ margin: 0 }}>
          Każdy CAM estymuje i jest powiadamiany o swoich rodzajach kosztu; CAM główny także o datach. W tabeli CAM-owie są w komórce CAM po przecinku.
        </p>
      </div>
    </Modal>
  );
}
