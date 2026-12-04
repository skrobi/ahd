import type { AcwpLine, AcwpLineState, AcwpQuery } from '../contracts/acwp';
import type { MockHandler } from './mockTransport';

// Zmiany ACWP – syntetyczne komórki (rodzaj × cost element × element WBS × okres; było / jest), z których liczone są poziomy jak w AcwpChanges.cs.
type Cell = { kind: string; ce: string; wbs: string; period: string; before: number; after: number };

const elements: Record<string, Array<[string, string]>> = {
  Hours: [['92212550', 'Robocizna bezpośrednia'], ['92212560', 'Robocizna – nadgodziny']],
  Materials: [['51105550', 'Materiały produkcyjne'], ['51105560', 'Części zamienne'], ['51105570', 'Materiały pomocnicze']],
  Other: [['54101000', 'Usługi obce'], ['55102000', 'Podróże służbowe']],
};
const wbs = Array.from({ length: 64 }, (_, i) => `AC-I39.1.${String(1 + (i % 8)).padStart(2, '0')}.${String(1 + Math.floor(i / 8)).padStart(2, '0')}`);
const periods = ['2026/09', '2026/10', '2026/11'];
const cells: Cell[] = [];
let seed = 7;
const rnd = () => ((seed = (seed * 16807) % 2147483647) / 2147483647);
for (const [kind, ces] of Object.entries(elements))
  for (const [ce] of ces)
    for (const w of wbs)
      for (const period of periods) {
        if (rnd() < 0.55) continue;
        const base = Math.round(rnd() * (kind === 'Materials' ? 40000 : kind === 'Hours' ? 25000 : 6000));
        const late = period === '2026/11';
        cells.push({ kind, ce, wbs: w, period, before: late && rnd() < 0.6 ? 0 : base, after: late ? base + Math.round(rnd() * 9000) : rnd() < 0.08 ? base - 1200 : base });
      }

const pins = [
  { pinId: 47, label: 'R-AC-2026-11-T48 #2 – 2026-12-01 07:40', isPeriodClose: false },
  { pinId: 46, label: 'R-AC-2026-11-T48 #1 – 2026-11-30 06:15', isPeriodClose: false },
  { pinId: 45, label: 'R-AC-2026-10-T44 #3 – 2026-11-02 09:12 · ★ zamknięcie 2026-10', isPeriodClose: true },
  { pinId: 44, label: 'R-AC-2026-10-T43 #1 – 2026-10-26 07:30', isPeriodClose: false },
];
const ceLabel = (kind: string, ce: string) => `${ce} – ${elements[kind]!.find(([c]) => c === ce)![1]}`;
const amount = (label: string, before: number, after: number) => ({ label, before, after, delta: after - before, percent: before === 0 ? null : Math.round(((after - before) / Math.abs(before)) * 1000) / 10 });

function selected(q: AcwpQuery) {
  return cells.filter((c) => (!q.kind || c.kind === q.kind) && (!q.wbsElements || q.wbsElements.includes(c.wbs)));
}
const levelNames = ['Rodzaj', 'Cost element', 'Element WBS', 'Okres'];
const keyOf = (c: Cell, depth: number) => [c.kind, ceLabel(c.kind, c.ce), c.wbs, c.period][depth]!;
function under(q: AcwpQuery, path: string[]) {
  return selected(q).filter((c) => path.every((p, i) => keyOf(c, i) === p));
}
function items(q: AcwpQuery, path: string[]) {
  const depth = path.length;
  const groups = new Map<string, { before: number; after: number }>();
  for (const c of under(q, path)) {
    const g = groups.get(keyOf(c, depth)) ?? { before: 0, after: 0 };
    g.before += c.before;
    g.after += c.after;
    groups.set(keyOf(c, depth), g);
  }
  return [...groups]
    .map(([label, g]) => ({ label, before: g.before, after: g.after, delta: g.after - g.before, hasChildren: depth < 3 }))
    .filter((i) => !q.onlyChanges || Math.abs(i.delta) >= 0.005)
    .sort((a, b) => Math.abs(b.delta) - Math.abs(a.delta) || a.label.localeCompare(b.label));
}

export const acwpMocks: Record<string, MockHandler> = {
  'Acwp.Overview': (params) => {
    const q = params as AcwpQuery;
    const data = selected(q);
    const kinds = ['Hours', 'Materials', 'Materials Overhead', 'Other'].filter((k) => !q.kind || k === q.kind);
    const sum = (k: string | null, side: 'before' | 'after') => data.filter((c) => !k || c.kind === k).reduce((s, c) => s + c[side], 0);
    const chartPeriods = ['2025/12', '2026/01', '2026/02', '2026/03', '2026/04', '2026/05', '2026/06', '2026/07', '2026/08', '2026/09', '2026/10', '2026/11'];
    const base: Record<string, number> = { Hours: 410000, Materials: 520000, Other: 90000 };
    const series = kinds.map((kind) => {
      const amounts = chartPeriods.map((_, i) => Math.round(base[kind]! * (0.7 + ((i * 37 + kind.length * 11) % 50) / 100) * (kind === 'Materials' && i === 11 ? 5 : 1)));
      const averages = amounts.map((_, i) => (i < 6 ? 0 : amounts.slice(i - 6, i).reduce((s, a) => s + a, 0) / 6));
      return { kind, amounts, averages, jumps: amounts.map((a, i) => averages[i]! > 0 && a > 3 * averages[i]!) };
    });
    let running = 18_400_000;
    const cumulative = chartPeriods.map((_, i) => (running += series.reduce((s, x) => s + x.amounts[i]!, 0)));
    const periodsMode = q.mode === 'periods';
    return {
      project: q.project,
      message: null,
      mode: q.mode,
      pins,
      before: q.before ?? 45,
      after: q.after ?? q.pinId ?? 47,
      periodPin: q.periodPin ?? 47,
      periods: ['2026/11', '2026/10', '2026/09'],
      beforePeriod: periodsMode ? (q.beforePeriod ?? '2026/10') : null,
      afterPeriod: periodsMode ? (q.afterPeriod ?? '2026/11') : null,
      beforeLabel: periodsMode ? `Okres ${q.beforePeriod ?? '2026/10'}` : pins.find((p) => p.pinId === (q.before ?? 45))!.label,
      afterLabel: periodsMode ? `Okres ${q.afterPeriod ?? '2026/11'}` : pins.find((p) => p.pinId === (q.after ?? q.pinId ?? 47))!.label,
      total: amount('ACWP razem', sum(null, 'before'), sum(null, 'after')),
      kinds: kinds.map((k) => amount(k, sum(k, 'before'), sum(k, 'after'))),
      chart: { source: pins[0]!.label, periods: chartPeriods, series, cumulative, note: 'Słupki – koszt zaksięgowany w okresie, linia – koszt narastająco na koniec okresu. Skok: przyrost > 3 × średni przyrost z 6 poprzednich okresów (jak reguła „Skok przyrostu kosztu”).' },
      jumps: series.flatMap((s) => s.jumps.flatMap((j, i) => (j ? [{ kind: s.kind, period: chartPeriods[i]!, amount: s.amounts[i]!, average: s.averages[i]! }] : []))),
      note: `Stan narastająco: było – ${pins[2]!.label}, jest – ${pins[0]!.label}. Koszt brutto bez rozliczenia wychodzącego w walucie kosztów przebiegu; rodzaj – Cost Category${q.wbsElements ? `; elementy WBS wiersza struktury: ${q.wbsElements.length}` : ''}. Dane przypięte w uruchomieniach – bez słownika „Wykluczenia” programu.`,
    };
  },
  'Acwp.Level': (params) => {
    const { query, path, limit } = params as { query: AcwpQuery; path: string[]; limit: number | null };
    const all = items(query, path);
    const shown = limit !== null && all.length > limit ? all.slice(0, limit) : all;
    const rest = all.slice(shown.length);
    const total = (list: typeof all, label: string) => amount(label, list.reduce((s, i) => s + i.before, 0), list.reduce((s, i) => s + i.after, 0));
    return { level: levelNames[path.length] ?? 'Okres', items: shown, rest: rest.length ? total(rest, `pozostałe: ${rest.length} pozycji`) : null, restCount: rest.length, total: total(all, levelNames[path.length] ?? '') };
  },
  'Acwp.Lines': (params) => {
    const { query, path, state } = params as { query: AcwpQuery; path: string[]; rest: boolean; state: AcwpLineState | null };
    const source = under(query, path).slice(0, 40);
    const lines: AcwpLine[] = source.flatMap((c, i) => {
      const s: AcwpLineState = c.before === 0 ? 'nowa' : c.after === 0 ? 'usunięta' : c.after !== c.before ? 'zmieniona' : 'bez zmian';
      return [{
        state: s, beforeAmount: c.before || null, afterAmount: c.after || null, delta: c.after - c.before, beforeQuantity: null, afterQuantity: c.kind === 'Hours' ? Math.round(c.after / 180) : null,
        wbsElement: c.wbs, costElement: c.ce, period: c.period, createdOn: `2026-${c.period.slice(5)}-1${i % 9}`, costElementName: elements[c.kind]!.find(([x]) => x === c.ce)![1],
        coObjectName: `Zlecenie ${c.wbs}`, currency: 'PLN', valueTranCurr: c.after, partnerObject: i % 3 ? null : 'DOSTAWCA 1200', originalMaterial: c.kind === 'Materials' ? `MAT-${1000 + i}` : null,
        purchaseOrder: c.kind === 'Materials' ? `45000${1200 + i}` : null, invoice: c.kind === 'Materials' ? `FV/${i}/2026` : null, order: null, file: `ACTUALS_AC_${c.period.replace('/', '-')}.xlsx`, row: 12 + i * 3,
      }];
    });
    const count = (s: AcwpLineState) => lines.filter((l) => l.state === s).length;
    const matching = lines.filter((l) => (state ? l.state === state : !query.onlyChanges || l.state !== 'bez zmian')).sort((a, b) => Math.abs(b.delta) - Math.abs(a.delta));
    const sum = (side: 'beforeAmount' | 'afterAmount') => lines.reduce((s, l) => s + (l[side] ?? 0), 0);
    return {
      title: `Linie źródłowe – ${path.length ? path[path.length - 1] : 'cały zakres porównania'}`, cells: source.length,
      sides: [{ side: 'było', lines: lines.filter((l) => l.beforeAmount !== null).length, sum: sum('beforeAmount'), truncated: false }, { side: 'jest', lines: lines.filter((l) => l.afterAmount !== null).length, sum: sum('afterAmount'), truncated: false }],
      new: count('nowa'), removed: count('usunięta'), changed: count('zmieniona'), unchanged: count('bez zmian'), shown: matching.length, matching: matching.length, lines: matching,
    };
  },
  'Acwp.Export': (params) => ({ done: true, message: `Zapisano zmiany ACWP: ${(params as AcwpQuery).project}_zmiany_ACWP.xlsx.`, path: 'C:\\Temp\\zmiany_ACWP.xlsx' }),
};
