import { useEffect, useRef, useState } from 'react';
import type { AcwpChart } from '../../../bridge/contracts/acwp';
import { axis, compact, kindLabel, money } from './acwp';

const H = 230;
const PAD = { left: 64, right: 72, top: 16, bottom: 34 };

/**
 * Trend kosztu (podsumowanie): słupki – przyrost miesięczny rodzajów (koszt zaksięgowany w okresie, lewa oś), skok – obrys w kolorze
 * ostrzeżenia; linia – koszt narastająco na koniec okresu (prawa oś). Najechanie na okres – kwoty w opisie pod wykresem.
 */
export function TrendChart({ chart }: { chart: AcwpChart }) {
  const [hover, setHover] = useState<number | null>(null);
  // Szerokość wykresu = szerokość kontenera (napisy w stałym rozmiarze, bez skalowania SVG).
  const box = useRef<HTMLElement>(null);
  const [W, setW] = useState(920);
  useEffect(() => {
    const el = box.current;
    if (!el) return;
    const observer = new ResizeObserver(([e]) => e && setW(Math.max(480, Math.round(e.contentRect.width))));
    observer.observe(el);
    return () => observer.disconnect();
  }, []);
  const n = chart.periods.length;
  const bars = axis(chart.series.flatMap((s) => s.amounts));
  const line = axis(chart.cumulative.map((v) => v - Math.min(...chart.cumulative) * 0.98));
  const base = Math.min(...chart.cumulative) * 0.98;
  const plotW = W - PAD.left - PAD.right;
  const plotH = H - PAD.top - PAD.bottom;
  const slot = plotW / Math.max(1, n);
  const barW = Math.min(18, (slot * 0.72) / Math.max(1, chart.series.length));
  const y = (v: number) => PAD.top + plotH - ((v - bars.min) / bars.span) * plotH;
  const yLine = (v: number) => PAD.top + plotH - ((v - base - line.min) / line.span) * plotH;
  const ticks = [0, 0.25, 0.5, 0.75, 1].map((t) => bars.min + t * bars.span);
  const shown = hover ?? n - 1;

  return (
    <figure ref={box} className="acwp-chart">
      <svg width={W} height={H} viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Przyrost miesięczny kosztu rodzajów i koszt narastająco" onMouseLeave={() => setHover(null)}>
        {ticks.map((t) => (
          <g key={t}>
            <line className="acwp-chart__grid" x1={PAD.left} x2={W - PAD.right} y1={y(t)} y2={y(t)} />
            <text className="acwp-chart__tick" x={PAD.left - 6} y={y(t) + 4} textAnchor="end">{compact(t)}</text>
          </g>
        ))}
        {[0, 0.5, 1].map((t) => (
          <text key={t} className="acwp-chart__tick" x={W - PAD.right + 6} y={PAD.top + plotH - t * plotH + 4}>{compact(base + line.min + t * line.span)}</text>
        ))}
        {chart.periods.map((p, i) => (
          <g key={p} onMouseEnter={() => setHover(i)}>
            <rect className={`acwp-chart__slot${i === shown ? ' is-active' : ''}`} x={PAD.left + i * slot} y={PAD.top} width={slot} height={plotH} />
            {chart.series.map((s, k) => {
              const v = s.amounts[i] ?? 0;
              const x = PAD.left + i * slot + (slot - barW * chart.series.length) / 2 + k * barW;
              return (
                <rect key={s.kind} className={`acwp-chart__bar kind-${s.kind}${s.jumps[i] ? ' is-jump' : ''}`} x={x} y={Math.min(y(v), y(0))} width={barW - 2}
                  height={Math.max(1, Math.abs(y(v) - y(0)))}>
                  <title>{`${p} · ${kindLabel[s.kind] ?? s.kind}: ${money(v)}${s.jumps[i] ? ` – skok (średnia ${money(s.averages[i])})` : ''}`}</title>
                </rect>
              );
            })}
            <text className="acwp-chart__tick" x={PAD.left + i * slot + slot / 2} y={H - 12} textAnchor="middle">{p}</text>
          </g>
        ))}
        <polyline className="acwp-chart__line" points={chart.cumulative.map((v, i) => `${PAD.left + i * slot + slot / 2},${yLine(v)}`).join(' ')} />
        {chart.cumulative.map((v, i) => <circle key={i} className="acwp-chart__dot" cx={PAD.left + i * slot + slot / 2} cy={yLine(v)} r={i === shown ? 4 : 2.5} />)}
      </svg>
      <figcaption className="acwp-chart__legend">
        <strong>{chart.periods[shown]}</strong>
        {chart.series.map((s) => (
          <span key={s.kind} className={s.jumps[shown] ? 'is-jump' : undefined}>
            <i className={`acwp-swatch kind-${s.kind}`} />
            {kindLabel[s.kind] ?? s.kind}: {money(s.amounts[shown])}
            {s.jumps[shown] && <em> – skok ({(s.amounts[shown]! / Math.max(1, s.averages[shown]!)).toLocaleString('pl-PL', { maximumFractionDigits: 1 })} × średnia)</em>}
          </span>
        ))}
        <span>
          <i className="acwp-swatch is-line" />
          Narastająco: {money(chart.cumulative[shown])}
        </span>
      </figcaption>
      <p className="muted acwp-chart__note">{chart.note} Dane: {chart.source}.</p>
    </figure>
  );
}
