import { useEffect, useRef, useState } from 'react';
import { bridge } from '../../../bridge/bridge';
import type { AcwpAmount, AcwpLevel, AcwpOverview, AcwpQuery } from '../../../bridge/contracts/acwp';
import { BridgeError } from '../../../bridge/types';
import { Alert, Button, EmptyState, LoadingIndicator, PageHeader, useNotify } from '../../../ui/components';
import { Icon } from '../../../ui/icons';
import { acwpEntry, initialQuery, kindLabel, KINDS, money, percent, shareOf, signed, trend } from './acwp';
import { LinesWindow, type LinesTarget } from './LinesWindow';
import { TrendChart } from './TrendChart';
import './acwp.css';

const LIMIT = 50;
const LEVELS = ['Rodzaj', 'Cost element', 'Element WBS', 'Okres'];

/**
 * Ekran „Zmiany ACWP” programu (trasa /projects/<kod>/acwp; dotąd okno WPF) – od ogółu do szczegółu:
 * 0. Porównanie – co z czym (dwa uruchomienia albo okres do okresu), rodzaj kosztu, zakres (wiersz struktury);
 * 1. Podsumowanie – ACWP razem i rodzaje kosztu (było → jest, zmiana), sygnały (skoki przyrostu), trend 12 okresów;
 * 2. Skąd zmiana – jeden poziom naraz: rodzaj → cost element → element WBS → okres, od największej zmiany, z udziałem w zmianie;
 * 3. Linie źródłowe – ACTUALS pozycji w osobnym oknie.
 */
export function AcwpScreen({ code }: { code: string }) {
  const entry = acwpEntry(code);
  const { notify, notifyError } = useNotify();
  const [query, setQuery] = useState<AcwpQuery>(() => initialQuery(code, entry));
  const [overview, setOverview] = useState<AcwpOverview | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  // Zapytanie z wartościami wybranymi na serwerze (uruchomienia, okresy) – podstawa poziomów i linii.
  const [resolved, setResolved] = useState<AcwpQuery | null>(null);
  const [path, setPath] = useState<string[]>([]);
  const [all, setAll] = useState(false);
  const [level, setLevel] = useState<AcwpLevel | null>(null);
  const [levelError, setLevelError] = useState<string | null>(null);
  const [lines, setLines] = useState<LinesTarget | null>(null);
  const [showChart, setShowChart] = useState(true);
  const [exporting, setExporting] = useState(false);
  const detail = useRef<HTMLElement>(null);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    bridge()
      .call('Acwp.Overview', query, { timeoutMs: 5 * 60_000, signal: controller.signal })
      .then((o) => {
        setOverview(o);
        setPath([]);
        setAll(false);
        setResolved(o.message ? null : { ...query, mode: o.mode, before: o.before, after: o.after, periodPin: o.periodPin, beforePeriod: o.beforePeriod, afterPeriod: o.afterPeriod });
      })
      .catch((e) => !controller.signal.aborted && setError(e instanceof Error ? e.message : String(e)))
      .finally(() => !controller.signal.aborted && setLoading(false));
    return () => controller.abort();
  }, [query]);

  useEffect(() => {
    if (!resolved) return;
    const controller = new AbortController();
    setLevelError(null);
    bridge()
      .call('Acwp.Level', { query: resolved, path, limit: all ? null : LIMIT }, { timeoutMs: 5 * 60_000, signal: controller.signal })
      .then(setLevel)
      .catch((e) => {
        if (controller.signal.aborted) return;
        setLevelError(e instanceof Error ? e.message : String(e));
        if (e instanceof BridgeError && e.code === 'Stale') setPath([]);
      });
    return () => controller.abort();
  }, [resolved, path, all]);

  const change = (patch: Partial<AcwpQuery>) => setQuery((q) => ({ ...q, ...(resolved ?? {}), ...patch }));
  const drill = (next: string[]) => {
    setPath(next);
    setAll(false);
    detail.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  };

  const exportExcel = async () => {
    if (!resolved) return;
    setExporting(true);
    try {
      const r = await bridge().call('Acwp.Export', resolved, { timeoutMs: 10 * 60_000 });
      notify({ tone: r.done ? 'ok' : 'info', title: 'Zmiany ACWP do Excela', message: r.message });
    } catch (e) {
      notifyError('Zapis do Excela nieudany', e);
    } finally {
      setExporting(false);
    }
  };

  const back = `/projects/${encodeURIComponent(code)}/${entry.from === 'structure' ? 'structure' : 'run'}`;
  const scope = [
    query.wbsElements ? `${entry.scope ?? 'wiersz struktury'} (${query.wbsElements.length} el. WBS z poddrzewem)` : 'cały program',
    query.costElement ? `cost element ${query.costElement}` : null,
  ].filter(Boolean).join(' · ');
  const o = overview && !overview.message ? overview : null;

  return (
    <div className="ui-page acwp">
      <PageHeader
        back={{ to: back, label: `Program ${code} – ${entry.from === 'structure' ? 'Struktura' : 'Przebieg'}` }}
        title="Zmiany ACWP"
        subtitle="Co zmieniło się w koszcie rzeczywistym, gdzie i na podstawie których linii ACTUALS – od ogółu do szczegółu."
        actions={
          <Button icon="download" onClick={() => void exportExcel()} busy={exporting} disabled={!resolved}
            title="Arkusze: wszystkie pozycje drzewa zmian (bez limitu), rodzaje, przyrosty ze skokami, opis">
            Do Excela
          </Button>
        }
      />

      {/* 0. Porównanie */}
      <section className="acwp-compare" aria-label="Porównanie">
        <div className="acwp-compare__row">
          <div className="acwp-seg" role="tablist" aria-label="Wariant porównania">
            <button type="button" role="tab" aria-selected={query.mode === 'runs'} className={query.mode === 'runs' ? 'is-active' : undefined} onClick={() => change({ mode: 'runs' })}
              title="Stan narastająco w dwóch uruchomieniach przebiegu">
              Dwa uruchomienia
            </button>
            <button type="button" role="tab" aria-selected={query.mode === 'periods'} className={query.mode === 'periods' ? 'is-active' : undefined}
              onClick={() => change({ mode: 'periods', beforePeriod: null, afterPeriod: null })} title="Koszt zaksięgowany w dwóch okresach jednego uruchomienia">
              Okres do okresu
            </button>
          </div>
          {o && o.mode === 'runs' && (
            <>
              <label className="acwp-field">
                <span>Było</span>
                <select value={o.before ?? ''} onChange={(e) => change({ before: Number(e.target.value) })}>
                  {o.pins.map((p) => <option key={p.pinId} value={p.pinId}>{p.label}</option>)}
                </select>
              </label>
              <Button variant="ghost" icon="sort" aria-label="Zamień było i jest" title="Zamień było i jest" onClick={() => change({ before: o.after, after: o.before })} />
              <label className="acwp-field">
                <span>Jest</span>
                <select value={o.after ?? ''} onChange={(e) => change({ after: Number(e.target.value) })}>
                  {o.pins.map((p) => <option key={p.pinId} value={p.pinId}>{p.label}</option>)}
                </select>
              </label>
            </>
          )}
          {o && o.mode === 'periods' && (
            <>
              <label className="acwp-field">
                <span>Uruchomienie</span>
                <select value={o.periodPin ?? ''} onChange={(e) => change({ periodPin: Number(e.target.value), beforePeriod: null, afterPeriod: null })}>
                  {o.pins.map((p) => <option key={p.pinId} value={p.pinId}>{p.label}</option>)}
                </select>
              </label>
              <label className="acwp-field">
                <span>Było – okres</span>
                <select value={o.beforePeriod ?? ''} onChange={(e) => change({ beforePeriod: e.target.value })}>
                  {o.periods.map((p) => <option key={p} value={p}>{p}</option>)}
                </select>
              </label>
              <label className="acwp-field">
                <span>Jest – okres</span>
                <select value={o.afterPeriod ?? ''} onChange={(e) => change({ afterPeriod: e.target.value })}>
                  {o.periods.map((p) => <option key={p} value={p}>{p}</option>)}
                </select>
              </label>
            </>
          )}
        </div>
        <div className="acwp-compare__row">
          <div className="acwp-seg" role="tablist" aria-label="Rodzaj kosztu">
            {[null, ...KINDS].map((k) => (
              <button key={k ?? 'all'} type="button" role="tab" aria-selected={query.kind === k} className={query.kind === k ? 'is-active' : undefined} onClick={() => change({ kind: k })}>
                {k ? kindLabel[k] : 'Wszystkie rodzaje'}
              </button>
            ))}
          </div>
          <label className="acwp-check" title="Pozycje bez zmiany kwoty ukryte">
            <input type="checkbox" checked={query.onlyChanges} onChange={(e) => change({ onlyChanges: e.target.checked })} /> Tylko zmiany
          </label>
          <span className="ui-grow" />
          <span className="acwp-scope">
            Zakres: <strong>{scope}</strong>
            {(query.wbsElements || query.costElement) && (
              <Button variant="ghost" size="sm" icon="x" onClick={() => change({ wbsElements: null, costElement: null })} title="Pokaż cały program">Cały program</Button>
            )}
          </span>
        </div>
      </section>

      {error && <Alert tone="error" title="Nie udało się wczytać zmian ACWP" action={<Button onClick={() => setQuery({ ...query })}>Ponów</Button>}>{error}</Alert>}
      {!overview && !error && <LoadingIndicator label="Wczytywanie uruchomień i kosztów…" />}
      {overview?.message && <EmptyState icon="pulse" title="Brak danych do porównania" description={overview.message} />}

      {o && o.total && (
        <div className={loading ? 'acwp-body is-loading' : 'acwp-body'}>
          {/* 1. Podsumowanie */}
          <section className="acwp-section" aria-labelledby="acwp-summary">
            <h2 id="acwp-summary" className="acwp-section__title"><span className="acwp-step">1</span> Podsumowanie</h2>
            <p className="muted acwp-sides">
              <span><b>Było:</b> {o.beforeLabel}</span>
              <span><b>Jest:</b> {o.afterLabel}</span>
            </p>
            <div className="acwp-cards">
              <TotalCard amount={o.total} />
              {o.kinds.map((k) => (
                <KindCard key={k.label} amount={k} share={shareOf(k.delta, o.kinds.map((x) => x.delta))} onOpen={() => drill([k.label])} />
              ))}
            </div>
            <div className={`acwp-signals${o.jumps.length ? ' has-jumps' : ''}`}>
              <Icon name={o.jumps.length ? 'alert' : 'check'} />
              {o.jumps.length === 0 ? (
                <span>Brak skoków przyrostu kosztu w ostatnich 12 okresach.</span>
              ) : (
                <div>
                  <strong>Skoki przyrostu kosztu ({o.jumps.length})</strong> – przyrost w okresie ponad 3 × średni przyrost z 6 poprzednich okresów:
                  <ul>
                    {o.jumps.slice(0, 5).map((j) => (
                      <li key={`${j.kind}|${j.period}`}>
                        <button type="button" className="acwp-link" onClick={() => drill([j.kind])}>{kindLabel[j.kind] ?? j.kind}</button> · {j.period}: przyrost {money(j.amount)}{' '}
                        <span className="muted">(średnia {money(j.average)}, {(j.amount / Math.max(1, j.average)).toLocaleString('pl-PL', { maximumFractionDigits: 1 })} ×)</span>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </div>
            {o.chart && (
              <div className="acwp-trend">
                <button type="button" className="acwp-trend__toggle" aria-expanded={showChart} onClick={() => setShowChart((v) => !v)}>
                  <Icon name={showChart ? 'down' : 'next'} /> Trend – przyrost miesięczny i koszt narastająco (12 okresów)
                </button>
                {showChart && <TrendChart chart={o.chart} />}
              </div>
            )}
          </section>

          {/* 2. Skąd zmiana */}
          <section ref={detail} className="acwp-section" aria-labelledby="acwp-where">
            <h2 id="acwp-where" className="acwp-section__title"><span className="acwp-step">2</span> Skąd zmiana</h2>
            <nav className="acwp-crumbs" aria-label="Poziom">
              <button type="button" className="acwp-link" onClick={() => drill([])} aria-current={path.length === 0 || undefined}>Wszystkie rodzaje</button>
              {path.map((p, i) => (
                <span key={p}>
                  <Icon name="next" />
                  <button type="button" className="acwp-link" onClick={() => drill(path.slice(0, i + 1))} aria-current={i === path.length - 1 || undefined}>
                    {i === 0 ? kindLabel[p] ?? p : p}
                  </button>
                </span>
              ))}
              <span className="ui-grow" />
              {path.length > 0 && (
                <Button size="sm" icon="file" onClick={() => setLines({ path, rest: false, limit: null, label: path[path.length - 1]! })}>
                  Linie źródłowe tej pozycji
                </Button>
              )}
            </nav>
            <p className="muted acwp-hint">
              {LEVELS.slice(path.length).join(' → ')} · kliknij pozycję, aby zejść niżej; <Icon name="file" /> – linie ACTUALS pozycji.
            </p>
            {levelError && <Alert tone="error" title="Nie udało się wczytać poziomu">{levelError}</Alert>}
            {!level && !levelError && <LoadingIndicator label="Wczytywanie pozycji…" />}
            {level && <LevelTable level={level} path={path} onDrill={drill} onLines={setLines} onAll={() => setAll(true)} />}
          </section>

          <details className="acwp-note">
            <summary>Skąd są dane i ograniczenia</summary>
            <p>{o.note}</p>
          </details>
        </div>
      )}

      {lines && resolved && <LinesWindow query={resolved} target={lines} onClose={() => setLines(null)} />}
    </div>
  );
}

function Delta({ amount }: { amount: AcwpAmount }) {
  return (
    <span className={`acwp-delta ${trend(amount.delta)}`}>
      {amount.delta > 0.005 ? '▲' : amount.delta < -0.005 ? '▼' : '•'} {signed(amount.delta)} <small>{percent(amount.percent)}</small>
    </span>
  );
}

function TotalCard({ amount }: { amount: AcwpAmount }) {
  return (
    <div className="acwp-card is-total">
      <span className="acwp-card__label">ACWP razem – jest</span>
      <strong className="acwp-card__value">{money(amount.after)}</strong>
      <span className="muted">było {money(amount.before)}</span>
      <Delta amount={amount} />
    </div>
  );
}

function KindCard({ amount, share, onOpen }: { amount: AcwpAmount; share: number; onOpen: () => void }) {
  const flat = Math.abs(amount.delta) < 0.005;
  return (
    <button type="button" className={`acwp-card kind-${amount.label}`} onClick={onOpen} disabled={flat} title={flat ? 'Bez zmiany' : 'Pokaż, skąd zmiana w tym rodzaju'}>
      <span className="acwp-card__label"><i className={`acwp-swatch kind-${amount.label}`} />{kindLabel[amount.label] ?? amount.label}</span>
      <strong className="acwp-card__value">{money(amount.after)}</strong>
      <span className="muted">było {money(amount.before)}</span>
      <Delta amount={amount} />
      <span className="acwp-share" title="Udział w zmianie ACWP (wartości bezwzględne)">
        <span style={{ width: `${Math.round(share * 100)}%` }} />
      </span>
      <span className="muted acwp-card__share">{Math.round(share * 100)}% zmiany</span>
    </button>
  );
}

function LevelTable({ level, path, onDrill, onLines, onAll }: {
  level: AcwpLevel;
  path: string[];
  onDrill: (path: string[]) => void;
  onLines: (target: LinesTarget) => void;
  onAll: () => void;
}) {
  const deltas = [...level.items.map((i) => i.delta), level.rest?.delta ?? 0];
  const max = Math.max(...deltas.map(Math.abs), 0.01);
  if (level.items.length === 0) return <EmptyState icon="check" title="Brak zmian na tym poziomie" description="Odznacz „Tylko zmiany”, aby zobaczyć wszystkie pozycje." />;
  return (
    <div className="acwp-level">
      <table>
        <thead>
          <tr>
            <th>{level.level}</th>
            <th className="num">Było</th>
            <th className="num">Jest</th>
            <th className="num">Zmiana</th>
            <th className="acwp-bar-col">Udział w zmianie</th>
            <th aria-label="Linie" />
          </tr>
        </thead>
        <tbody>
          {level.items.map((item) => {
            const share = shareOf(item.delta, deltas);
            return (
              <tr key={item.label} className={item.hasChildren ? 'is-drill' : undefined}
                onClick={() => (item.hasChildren ? onDrill([...path, item.label]) : onLines({ path: [...path, item.label], rest: false, limit: null, label: item.label }))}>
                <td>
                  <div className="acwp-item">
                    {path.length === 0 && <i className={`acwp-swatch kind-${item.label}`} />}
                    <span className={path.length >= 2 ? 'mono' : undefined}>{path.length === 0 ? kindLabel[item.label] ?? item.label : item.label}</span>
                    {item.hasChildren && <Icon name="next" className="acwp-chevron" />}
                  </div>
                </td>
                <td className="num">{money(item.before)}</td>
                <td className="num">{money(item.after)}</td>
                <td className={`num ${trend(item.delta)}`}>{signed(item.delta)}</td>
                <td className="acwp-bar-col">
                  <div className="acwp-bar__wrap">
                    <span className="acwp-bar__track"><span className={`acwp-bar ${trend(item.delta)}`} style={{ width: `${(Math.abs(item.delta) / max) * 100}%` }} /></span>
                    <span className="acwp-bar__pct">{Math.round(share * 100)}%</span>
                  </div>
                </td>
                <td>
                  <Button variant="ghost" size="sm" icon="file" aria-label={`Linie źródłowe – ${item.label}`} title="Linie źródłowe ACTUALS"
                    onClick={(e) => {
                      e.stopPropagation();
                      onLines({ path: [...path, item.label], rest: false, limit: null, label: item.label });
                    }} />
                </td>
              </tr>
            );
          })}
          {level.rest && (
            <tr className="acwp-rest">
              <td>
                {level.rest.label}{' '}
                <button type="button" className="acwp-link" onClick={onAll}>Pokaż wszystkie</button>
              </td>
              <td className="num">{money(level.rest.before)}</td>
              <td className="num">{money(level.rest.after)}</td>
              <td className={`num ${trend(level.rest.delta)}`}>{signed(level.rest.delta)}</td>
              <td className="acwp-bar-col">
                <div className="acwp-bar__wrap">
                  <span className="acwp-bar__track"><span className={`acwp-bar ${trend(level.rest.delta)}`} style={{ width: `${(Math.abs(level.rest.delta) / max) * 100}%` }} /></span>
                  <span className="acwp-bar__pct">{Math.round(shareOf(level.rest.delta, deltas) * 100)}%</span>
                </div>
              </td>
              <td>
                <Button variant="ghost" size="sm" icon="file" aria-label="Linie źródłowe pozostałych pozycji" title="Linie źródłowe pozostałych pozycji"
                  onClick={() => onLines({ path, rest: true, limit: LIMIT, label: `${path[path.length - 1] ?? 'wszystkie rodzaje'} – ${level.rest!.label}` })} />
              </td>
            </tr>
          )}
        </tbody>
        <tfoot>
          <tr>
            <td>Razem</td>
            <td className="num">{money(level.total.before)}</td>
            <td className="num">{money(level.total.after)}</td>
            <td className={`num ${trend(level.total.delta)}`}>{signed(level.total.delta)}</td>
            <td colSpan={2} />
          </tr>
        </tfoot>
      </table>
    </div>
  );
}
