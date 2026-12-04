import { useEffect, useMemo, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { AcwpLine, AcwpLineState, AcwpLines, AcwpQuery } from '../../../bridge/contracts/acwp';
import { Alert, Button, LoadingIndicator, Modal, SearchInput } from '../../../ui/components';
import { money, moneyExact, signed, trend } from './acwp';

/** Pozycja, której linie pokazuje okno: ścieżka od rodzaju; rest – pozostałe pozycje poziomu poza limitem. */
export type LinesTarget = { path: string[]; rest: boolean; limit: number | null; label: string };

const STATES: Array<{ state: AcwpLineState | null; label: string; count: (l: AcwpLines) => number }> = [
  { state: null, label: 'Zmiany', count: (l) => l.new + l.removed + l.changed },
  { state: 'nowa', label: 'Nowe', count: (l) => l.new },
  { state: 'usunięta', label: 'Usunięte', count: (l) => l.removed },
  { state: 'zmieniona', label: 'Zmienione', count: (l) => l.changed },
  { state: 'bez zmian', label: 'Bez zmian', count: (l) => l.unchanged },
];

/**
 * Poziom 3 – linie źródłowe ACTUALS pozycji w osobnym oknie: najpierw liczby (strony „było” / „jest”, stany linii), potem tabela od największej
 * zmiany; kolumny podstawowe, „Szczegóły SAP” – pola dokumentu (waluta, partner, materiał, zamówienie, faktura, zlecenie, plik i wiersz).
 */
export function LinesWindow({ query, target, onClose }: { query: AcwpQuery; target: LinesTarget; onClose: () => void }) {
  const [state, setState] = useState<AcwpLineState | null>(null);
  const [data, setData] = useState<AcwpLines | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [text, setText] = useState('');
  const [details, setDetails] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    setError(null);
    bridge()
      .call('Acwp.Lines', { query: { ...query, onlyChanges: true }, path: target.path, rest: target.rest, limit: target.limit, state }, { timeoutMs: 5 * 60_000, signal: controller.signal })
      .then(setData)
      .catch((e) => !controller.signal.aborted && setError(e instanceof Error ? e.message : String(e)));
    return () => controller.abort();
  }, [state]); // eslint-disable-line react-hooks/exhaustive-deps

  const rows = useMemo(() => {
    const t = text.trim().toLowerCase();
    if (!data || !t) return data?.lines ?? [];
    return data.lines.filter((l) => [l.wbsElement, l.costElement, l.coObjectName, l.partnerObject, l.originalMaterial, l.purchaseOrder, l.invoice, l.order, l.file].some((v) => v?.toLowerCase().includes(t)));
  }, [data, text]);

  return (
    <Modal open wide title={`Linie źródłowe – ${target.label}`} onClose={onClose} footer={<Button onClick={onClose}>Zamknij</Button>}>
      <div className="acwp-lines">
        {error && <Alert tone="error" title="Nie udało się wczytać linii">{error}</Alert>}
        {!data && !error && <LoadingIndicator label="Porównywanie linii ACTUALS obu uruchomień…" />}
        {data && (
          <>
            <div className="acwp-lines__sides">
              {data.sides.map((s) => (
                <div key={s.side} className="acwp-lines__side">
                  <span className="muted">{s.side === 'było' ? 'Było' : 'Jest'}</span>
                  <strong>{moneyExact(s.sum)}</strong>
                  <span className="muted">
                    {s.lines.toLocaleString('pl-PL')} linii{s.truncated ? ' (porównano 100 000 największych)' : ''}
                  </span>
                </div>
              ))}
              <div className="acwp-lines__side">
                <span className="muted">Zmiana</span>
                <strong className={trend((data.sides[1]?.sum ?? 0) - (data.sides[0]?.sum ?? 0))}>{signed((data.sides[1]?.sum ?? 0) - (data.sides[0]?.sum ?? 0), moneyExact)}</strong>
                <span className="muted">{data.cells.toLocaleString('pl-PL')} komórek (WBS × cost element × okres)</span>
              </div>
            </div>
            <div className="acwp-lines__bar">
              <div className="acwp-seg" role="tablist" aria-label="Stan linii">
                {STATES.map((s) => (
                  <button key={s.label} type="button" role="tab" aria-selected={state === s.state} className={state === s.state ? 'is-active' : undefined} onClick={() => setState(s.state)}>
                    {s.label} <span className="acwp-count">{s.count(data).toLocaleString('pl-PL')}</span>
                  </button>
                ))}
              </div>
              <SearchInput value={text} onChange={setText} placeholder="Szukaj: WBS, cost element, zamówienie, faktura, plik…" />
              <label className="acwp-check">
                <input type="checkbox" checked={details} onChange={(e) => setDetails(e.target.checked)} /> Szczegóły SAP
              </label>
            </div>
            {data.matching > data.shown && (
              <p className="muted">Pokazano {data.shown.toLocaleString('pl-PL')} z {data.matching.toLocaleString('pl-PL')} linii – z największą zmianą. Wszystkie – „Do Excela” albo węższa pozycja.</p>
            )}
            <div className="acwp-lines__table">
              <table>
                <thead>
                  <tr>
                    <th>Stan</th>
                    <th className="num">Było</th>
                    <th className="num">Jest</th>
                    <th className="num">Zmiana</th>
                    <th>Element WBS</th>
                    <th>Cost element</th>
                    <th>Okres</th>
                    <th>Created on</th>
                    <th>CO object name</th>
                    {details && (
                      <>
                        <th className="num">Ilość było</th>
                        <th className="num">Ilość jest</th>
                        <th>Waluta</th>
                        <th className="num">Value TranCurr</th>
                        <th>Partner object</th>
                        <th>Original material</th>
                        <th>Zamówienie</th>
                        <th>Faktura</th>
                        <th>Zlecenie</th>
                        <th>Plik</th>
                        <th className="num">Wiersz</th>
                      </>
                    )}
                  </tr>
                </thead>
                <tbody>
                  {rows.map((l, i) => <LineRow key={`${l.file}|${l.row}|${i}`} line={l} details={details} />)}
                  {rows.length === 0 && (
                    <tr>
                      <td colSpan={details ? 20 : 9} className="muted acwp-empty">Brak linii w tym stanie.</td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          </>
        )}
      </div>
    </Modal>
  );
}

function LineRow({ line: l, details }: { line: AcwpLine; details: boolean }) {
  return (
    <tr>
      <td><span className={`acwp-state is-${l.state.replace(' ', '-')}`}>{l.state}</span></td>
      <td className="num">{moneyExact(l.beforeAmount)}</td>
      <td className="num">{moneyExact(l.afterAmount)}</td>
      <td className={`num ${trend(l.delta)}`}>{signed(l.delta, moneyExact)}</td>
      <td className="mono">{l.wbsElement}</td>
      <td title={l.costElementName ?? undefined}>{l.costElement}{l.costElementName ? <span className="muted"> {l.costElementName}</span> : null}</td>
      <td>{l.period}</td>
      <td>{l.createdOn}</td>
      <td className="acwp-wrap">{l.coObjectName}</td>
      {details && (
        <>
          <td className="num">{l.beforeQuantity ?? ''}</td>
          <td className="num">{l.afterQuantity ?? ''}</td>
          <td>{l.currency}</td>
          <td className="num">{l.valueTranCurr === null ? '' : money(l.valueTranCurr)}</td>
          <td>{l.partnerObject}</td>
          <td>{l.originalMaterial}</td>
          <td>{l.purchaseOrder}</td>
          <td>{l.invoice}</td>
          <td>{l.order}</td>
          <td>{l.file}</td>
          <td className="num">{l.row}</td>
        </>
      )}
    </tr>
  );
}
