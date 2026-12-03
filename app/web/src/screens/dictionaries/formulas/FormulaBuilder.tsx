import { useEffect, useMemo, useRef, useState, type DragEvent } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { CasCell, CasPool, CasToken } from '../../../bridge/contracts/dictionaries';
import { Button, Modal } from '../../../ui/components';
import { backspace, defaultFormula, del, draftOf, insert, kindOf, label, move, moveCursor, palette, removeAt, type Draft, type PaletteBlock } from './formula';

type Props = {
  group: string;
  pool: CasPool;
  pools: CasPool[];
  /** Klocki pola; null – pula nienaliczana (nowa formuła). */
  tokens: CasToken[] | null;
  /** Sprawdzenie formuły w grupie (C#: budowa, narzut własny, zapętlenie) – pole edytowanej puli. */
  check: (tokens: CasToken[]) => Promise<CasCell | undefined>;
  /** Zatwierdź – klocki; „Kategoria nienaliczana” – null. */
  onDone: (tokens: CasToken[] | null) => void;
  onCancel: () => void;
};

type Dragged = { from: 'palette'; token: CasToken } | { from: 'formula'; index: number };

/**
 * Edytor formuły narzutu puli w grupie (jak okno WPF „Formuła narzutu”): paleta klocków (koszt bazowy, narzuty pul, wskaźniki,
 * + − × ÷ ( )) – kliknięcie wstawia przy kursorze, przeciągnięcie – w miejscu upuszczenia; klocki formuły – kliknięcie ustawia
 * kursor za klockiem, przeciągnięcie przestawia, × usuwa; Backspace / Delete / ← → / Home / End w polu formuły. Formuła do
 * czytania i kontrola poprawności na bieżąco (C#).
 */
export function FormulaBuilder({ group, pool, pools, tokens, check, onDone, onCancel }: Props) {
  const [draft, setDraft] = useState<Draft>(() => draftOf(tokens ?? []));
  const [result, setResult] = useState<CasCell | undefined>();
  const [checking, setChecking] = useState(true);
  const dragged = useRef<Dragged | null>(null);
  const [dropAt, setDropAt] = useState<number | null>(null);
  const area = useRef<HTMLDivElement>(null);
  const names = useMemo(() => new Map(pools.map((p) => [p.id, p.name])), [pools]);
  const blocks = useMemo(() => palette(pools, pool.id), [pools, pool.id]);
  const isNew = tokens === null;
  const key = draft.tokens.join(' ');

  // Kontrola na bieżąco (C#) – po chwili bez zmian.
  useEffect(() => {
    let live = true;
    setChecking(true);
    const timer = setTimeout(() => {
      void check(draft.tokens)
        .then((r) => live && setResult(r))
        .finally(() => live && setChecking(false));
    }, 150);
    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [key]); // eslint-disable-line react-hooks/exhaustive-deps

  const valid = !checking && !!result && result.problem === null;
  const add = (block: PaletteBlock, at?: number) => block.enabled && setDraft((d) => insert(d, block.token, at));

  const onDrop = (e: DragEvent, at: number) => {
    e.preventDefault();
    e.stopPropagation();
    const item = dragged.current;
    dragged.current = null;
    setDropAt(null);
    if (!item) return;
    setDraft((d) => (item.from === 'palette' ? insert(d, item.token, at) : move(d, item.index, at)));
    area.current?.focus();
  };
  // Upuszczenie na klocek: lewa połowa – przed nim, prawa – za nim.
  const dropIndex = (e: DragEvent, index: number) => {
    const rect = (e.currentTarget as HTMLElement).getBoundingClientRect();
    return e.clientX < rect.left + rect.width / 2 ? index : index + 1;
  };

  const paletteGroup = (title: string, items: PaletteBlock[]) => (
    <div className="fb-palette__group">
      <div className="fb-palette__title">{title}</div>
      <div className="fb-blocks">
        {items.map((b) => (
          <button
            key={b.token}
            type="button"
            className={`fb-block is-${b.kind}`}
            disabled={!b.enabled}
            title={b.tip || undefined}
            draggable={b.enabled}
            onDragStart={(e) => {
              dragged.current = { from: 'palette', token: b.token };
              e.dataTransfer.effectAllowed = 'copy';
              e.dataTransfer.setData('text/plain', b.token);
            }}
            onDragEnd={() => setDropAt(null)}
            onClick={() => {
              add(b);
              area.current?.focus();
            }}
          >
            {b.label}
          </button>
        ))}
      </div>
    </div>
  );

  return (
    <Modal
      open
      wide
      title={isNew ? `Narzut ${pool.name} w grupie ${group} – kategoria nienaliczana, nowa formuła` : `Narzut ${pool.name} w grupie ${group}`}
      onClose={onCancel}
      footer={
        <>
          <Button onClick={() => setDraft(draftOf(defaultFormula(pool.id)))} title="Formuła domyślna: Base cost elements × wskaźnik tej kategorii">
            Koszt × wskaźnik kategorii
          </Button>
          <Button onClick={() => setDraft(draftOf([]))}>Wyczyść</Button>
          <Button variant="danger" onClick={() => onDone(null)} disabled={isNew} title="Kategoria nie jest naliczana w tej grupie (pole macierzy puste)">
            Kategoria nienaliczana w grupie
          </Button>
          <span className="ui-grow" />
          <Button onClick={onCancel}>Anuluj</Button>
          <Button variant="primary" onClick={() => onDone(draft.tokens)} disabled={!valid} title={valid ? undefined : result?.problem ?? 'Sprawdzanie…'}>
            Zatwierdź
          </Button>
        </>
      }
    >
      <div className="fb">
        <p className="muted fb-help">
          Kliknij klocek z palety albo przeciągnij go do formuły. Pionowa kreska to kursor – miejsce wstawienia: kliknij klocek formuły, aby ustawić kursor
          za nim. Klocki formuły można przeciągać; × usuwa klocek; Backspace / Delete – klocek przed / za kursorem.
        </p>
        <div
          ref={area}
          className="fb-formula"
          tabIndex={0}
          role="textbox"
          aria-label="Formuła z klocków"
          onClick={() => setDraft((d) => moveCursor(d, d.tokens.length))}
          onKeyDown={(e) => {
            const actions: Record<string, (d: Draft) => Draft> = {
              Backspace: backspace,
              Delete: del,
              ArrowLeft: (d) => moveCursor(d, d.cursor - 1),
              ArrowRight: (d) => moveCursor(d, d.cursor + 1),
              Home: (d) => moveCursor(d, 0),
              End: (d) => moveCursor(d, d.tokens.length),
            };
            const action = actions[e.key];
            if (!action) return;
            e.preventDefault();
            setDraft(action);
          }}
          onDragOver={(e) => {
            e.preventDefault();
            setDropAt(draft.tokens.length);
          }}
          onDrop={(e) => onDrop(e, draft.tokens.length)}
        >
          {draft.tokens.map((token, i) => (
            <span key={`${i}-${token}`} className="fb-slot">
              {(draft.cursor === i || dropAt === i) && <span className={`fb-caret${dropAt === i ? ' is-drop' : ''}`} />}
              <span
                className={`fb-block is-${kindOf(token)}`}
                draggable
                onDragStart={(e) => {
                  dragged.current = { from: 'formula', index: i };
                  e.dataTransfer.effectAllowed = 'move';
                  e.dataTransfer.setData('text/plain', token);
                }}
                onDragOver={(e) => {
                  e.preventDefault();
                  e.stopPropagation();
                  setDropAt(dropIndex(e, i));
                }}
                onDrop={(e) => onDrop(e, dropIndex(e, i))}
                onClick={(e) => {
                  e.stopPropagation();
                  setDraft((d) => moveCursor(d, i + 1));
                  area.current?.focus();
                }}
              >
                {label(token, names)}
                <button
                  type="button"
                  className="fb-block__remove"
                  aria-label={`Usuń klocek ${label(token, names)}`}
                  onClick={(e) => {
                    e.stopPropagation();
                    setDraft((d) => removeAt(d, i));
                    area.current?.focus();
                  }}
                >
                  ×
                </button>
              </span>
            </span>
          ))}
          {(draft.cursor === draft.tokens.length || dropAt === draft.tokens.length) && <span className={`fb-caret${dropAt === draft.tokens.length ? ' is-drop' : ''}`} />}
          {draft.tokens.length === 0 && <span className="muted fb-empty">Formuła jest pusta – dodaj klocki z palety.</span>}
        </div>
        <div className="fb-readable">
          <div className="mono">{draft.tokens.length > 0 && result ? `= ${result.readable}` : ''}</div>
          <div className={checking ? 'muted' : valid ? 'fb-ok' : 'fb-bad'}>{checking ? 'Sprawdzanie…' : valid ? 'Formuła poprawna.' : result?.problem ?? 'Formuła jest pusta – dodaj klocki.'}</div>
        </div>
        <div className="fb-palette">
          {paletteGroup('Operatory', blocks.operators)}
          {paletteGroup('Koszt', blocks.cost)}
          {paletteGroup('Narzuty kategorii (wartość narzutu kategorii w tym samym wierszu)', blocks.pools)}
          {paletteGroup('Wskaźniki kategorii (słownik „Wskaźniki narzutu CAS”, wiersz wskaźników raportu)', blocks.rates)}
        </div>
      </div>
    </Modal>
  );
}

/** Sprawdzenie formuł grupy w C# – pole puli po zmianie (pusta formuła też ma wynik: „Formuła jest pusta”). */
export async function checkCell(formulas: Array<{ pool: number; tokens: CasToken[] | null }>, pool: number) {
  const cells = await bridge().call('CasFormulas.Check', { formulas });
  return cells.find((c) => c.pool === pool);
}
