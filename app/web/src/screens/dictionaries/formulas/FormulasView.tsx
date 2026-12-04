import { useEffect, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import { BridgeError } from '../../../bridge/types';
import { useBridgeEvent } from '../../../bridge/hooks';
import { navigate } from '../../../router/router';
import type { CasCell, CasFormulas, CasToken } from '../../../bridge/contracts/dictionaries';
import { Alert, Button, EmptyState, LoadingIndicator, Modal, PageHeader, useNotify } from '../../../ui/components';
import { checkCell, FormulaBuilder } from './FormulaBuilder';
import { cellTokens, changeKey, groupFormulas, setCell, toChanges, type Changes } from './formula';
import './formulas.css';

// Niezapisane zmiany zostają przy przejściu do innego ekranu i z powrotem (jak wersje robocze słowników).
let kept: Changes = new Map();
export const hasUnsavedFormulas = () => kept.size > 0;

/**
 * „Formuły narzutów CAS” (ekran Słowniki, trasa /dictionaries/formulas) – jak okno WPF macierzy: wiersze – grupy narzutowe, kolumny –
 * kategorie (pule, nazwy ze słowników); zaznaczone pole – kategoria naliczana w grupie, kliknięcie otwiera edytor formuły z klocków.
 * Zmiany zbierane i zapisywane razem („Zapisz”) w słowniku „Formuły narzutów CAS”; pole z problemem (zapętlenie, błąd formuły) –
 * czerwone, blokuje zapis.
 */
export function FormulasView() {
  const { notify, notifyError } = useNotify();
  const [data, setData] = useState<CasFormulas | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [changes, setChanges] = useState<Changes>(kept);
  // Wynik sprawdzenia pól grup ze zmianami (C#) – grupa → pola.
  const [checked, setChecked] = useState<Map<number, CasCell[]>>(new Map());
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState<{ group: number; pool: number } | null>(null);
  const [discarding, setDiscarding] = useState(false);

  const load = async (message = '') => {
    setBusy(true);
    setError(null);
    try {
      const result = await bridge().call('CasFormulas.Get');
      setData(result);
      setStatus(message || result.message);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };
  useEffect(() => void load(), []);
  // „Popraw w aplikacji” – słownik z filtrem na liście słowników (zgłoszenie czeka na odbiór: Dictionaries.TakeOpen).
  useBridgeEvent('Dictionaries.Open', () => navigate('/dictionaries'));

  const update = (next: Changes) => {
    kept = next;
    setChanges(next);
  };

  // Pola grup ze zmianami – sprawdzenie w C# (zapętlenia zależą od całej grupy).
  const recheck = async (d: CasFormulas, next: Changes, groups: number[]) => {
    const results = await Promise.all(groups.map(async (g) => [g, await bridge().call('CasFormulas.Check', { formulas: groupFormulas(d, next, g) })] as const));
    setChecked((current) => {
      const map = new Map(current);
      for (const [g, cells] of results) map.set(g, cells);
      return map;
    });
  };
  useEffect(() => {
    if (!data || changes.size === 0) return;
    const groups = [...new Set([...changes.keys()].map((k) => Number(k.split('|')[0])))];
    recheck(data, changes, groups).catch((e) => notifyError('Nie udało się sprawdzić formuł', e));
  }, [data]); // eslint-disable-line react-hooks/exhaustive-deps

  const cellOf = (group: number, pool: number): CasCell | undefined =>
    (checked.get(group) ?? data?.groups.find((g) => g.id === group)?.cells)?.find((c) => c.pool === pool);

  const done = (tokens: CasToken[] | null) => {
    if (!data || !editing) return;
    const next = setCell(data, changes, editing.group, editing.pool, tokens);
    update(next);
    setEditing(null);
    setStatus(next.size ? 'Niezapisane zmiany formuł – „Zapisz”, aby zapisać (zmienione pola – pogrubione).' : '');
    recheck(data, next, [editing.group]).catch((e) => notifyError('Nie udało się sprawdzić formuł', e));
  };

  const save = async () => {
    if (!data) return;
    const bad = data.groups.flatMap((g) => data.pools.map((p) => ({ g, p, cell: cellOf(g.id, p.id) }))).find((x) => x.cell?.problem && cellTokens(data, changes, x.g.id, x.p.id));
    if (bad) {
      setStatus(`Grupa ${bad.g.name}, kategoria ${bad.p.name}: ${bad.cell!.problem} – popraw formułę przed zapisem.`);
      return;
    }
    setBusy(true);
    try {
      const result = await bridge().call('CasFormulas.Save', { changes: toChanges(changes) });
      if (result.formulas) {
        update(new Map());
        setChecked(new Map());
        setData(result.formulas);
        setStatus(result.message);
        if (result.status === 'saved') notify({ tone: 'ok', title: 'Zapisano formuły narzutów CAS' });
      } else setStatus(result.message);
    } catch (e) {
      notifyError('Zapis formuł nieudany', e);
      if (e instanceof BridgeError && e.code === 'Stale') setStatus('Słowniki pul albo grup zmieniły się – odrzuć zmiany i wczytaj formuły ponownie.');
    } finally {
      setBusy(false);
    }
  };

  const discard = async () => {
    setDiscarding(false);
    update(new Map());
    setChecked(new Map());
    await load('Zmiany odrzucone.');
  };

  const edited = editing && data ? { group: data.groups.find((g) => g.id === editing.group)!, pool: data.pools.find((p) => p.id === editing.pool)! } : null;

  return (
    <div className="ui-page cf">
      <PageHeader
        back={{ to: '/dictionaries', label: 'Słowniki' }}
        title="Formuły narzutów CAS"
        subtitle="Wiersze – grupy narzutowe, kolumny – kategorie narzutu. Zaznaczone pole – kategoria naliczana w grupie; kliknij pole, aby zbudować albo zmienić formułę."
        actions={
          <>
            <Button icon="x" onClick={() => setDiscarding(true)} disabled={busy || changes.size === 0}>Odrzuć zmiany</Button>
            <Button variant="primary" icon="check" onClick={() => void save()} disabled={busy || changes.size === 0} busy={busy && !!data}>Zapisz</Button>
          </>
        }
      />
      {error && <Alert tone="error" title="Nie udało się wczytać słowników" action={<Button onClick={() => void load()}>Ponów</Button>}>{error}</Alert>}
      {!data && !error && <LoadingIndicator label="Wczytywanie kategorii, grup i formuł narzutów CAS…" />}
      {status && <div className="de-status"><span className="de-status__notice" title={status}>{status}</span></div>}
      {data && data.groups.length > 0 && data.pools.length > 0 && (
        <div className="cf-matrix">
          <table>
            <thead>
              <tr>
                <th className="cf-group">Grupa</th>
                <th className="cf-desc">Opis</th>
                {data.pools.map((p) => (
                  <th key={p.id} className="cf-pool" title={`${p.name} (${p.isFccom ? 'FCCOM' : 'koszt'})`}>
                    <span>{p.name}</span>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {data.groups.map((g) => (
                <tr key={g.id}>
                  <td className="cf-group">{g.name}</td>
                  <td className="cf-desc" title={g.description}>{g.description}</td>
                  {data.pools.map((p) => {
                    const tokens = cellTokens(data, changes, g.id, p.id);
                    const cell = tokens ? cellOf(g.id, p.id) : undefined;
                    const changed = changes.has(changeKey(g.id, p.id));
                    const tip = tokens
                      ? `${p.name} = ${cell?.readable ?? '…'}${cell?.problem ? `\n⚠ ${cell.problem}` : ''}\nKliknij, aby zmienić.`
                      : `${p.name} – nienaliczana w grupie ${g.name}. Kliknij, aby zbudować formułę.`;
                    return (
                      <td key={p.id} className="cf-cell">
                        <button
                          type="button"
                          className={['cf-box', tokens && 'is-applied', changed && 'is-changed', cell?.problem && 'is-problem'].filter(Boolean).join(' ')}
                          title={tip}
                          aria-label={tip}
                          disabled={busy}
                          onClick={() => setEditing({ group: g.id, pool: p.id })}
                        >
                          {tokens ? '✓' : ''}
                        </button>
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {data && (data.groups.length === 0 || data.pools.length === 0) && <EmptyState icon="book" title={data.message || 'Brak grup albo kategorii narzutu'} />}

      {edited && data && (
        <FormulaBuilder
          group={edited.group.name}
          pool={edited.pool}
          pools={data.pools}
          tokens={cellTokens(data, changes, edited.group.id, edited.pool.id)}
          check={(tokens) => checkCell(groupFormulas(data, changes, edited.group.id, { pool: edited.pool.id, tokens }), edited.pool.id)}
          onDone={done}
          onCancel={() => setEditing(null)}
        />
      )}

      <Modal
        open={discarding}
        title="Odrzucić zmiany formuł?"
        onClose={() => setDiscarding(false)}
        footer={
          <>
            <Button onClick={() => setDiscarding(false)}>Zostaw</Button>
            <Button variant="danger" onClick={() => void discard()}>Odrzuć zmiany</Button>
          </>
        }
      >
        Formuły wrócą do wersji zapisanej w bazie ({changes.size} zmienionych pól przepadnie).
      </Modal>
    </div>
  );
}
