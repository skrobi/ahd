import type { CamCalc, CamDraft, CamEditor, CamKind, CamLine, CamProgress, CamResults, CamScope, CamTask, CamTaskProgress, CamWorkRow, CamWorklist, SummaryTile } from '../contracts/cam';
import { MockError, type MockHandler } from './mockTransport';

// Atrapa ekranu CAM – lista zadań cyklu, formularz estymacji (wyliczenia w skrócie jak CamScreen.Calculate), wyniki EV i postęp.
const pl = (v: number, d = 0) => new Intl.NumberFormat('pl-PL', { minimumFractionDigits: d, maximumFractionDigits: d, useGrouping: 'always' } as unknown as Intl.NumberFormatOptions).format(v);
const cycleText = 'Estymacje: okres 2026-11 (termin 2026-11-27) – BH-KITS, M28';

type Wp = { project: string; wp: string; name: string; production: boolean; baselineFinish: string; currency: string; rate: number; bac: number; acwp: number };
type Est = { status: string; forecastStart: string | null; forecastFinish: string | null; actualStart: string | null; actualFinish: string | null; justification: string;
  hours: CamLine[]; materials: CamLine[]; others?: CamLine[]; overheads?: CamLine[]; reviewNote: string | null; history: string[] };

// Estymacja dzielona: WP-4 – część CAM-a 0412 tylko z godzinami (materiały i inne koszty – inny CAM, daty – CAM główny).
const parts: Record<string, { kinds: CamKind[]; main: boolean; part: string }> = { 'PAF/WP-4': { kinds: ['hours'], main: false, part: 'godziny' } };

const wps: Wp[] = [
  { project: 'PAF', wp: 'WP-1', name: 'Montaż kadłuba', production: true, baselineFinish: '2028-01-31', currency: 'PLN', rate: 152, bac: 1_152_800, acwp: 701_360 },
  { project: 'PAF', wp: 'WP-4', name: 'Instalacja elektryczna', production: false, baselineFinish: '2027-06-30', currency: 'PLN', rate: 158, bac: 420_000, acwp: 380_500 },
  { project: 'M28', wp: 'WP-7', name: 'Oprzyrządowanie', production: true, baselineFinish: '2027-03-31', currency: 'PLN', rate: 149, bac: 260_000, acwp: 120_000 },
];
const estimates = new Map<string, Est>([
  ['PAF/WP-1', { status: 'Do zrobienia', forecastStart: '2025-03-03', forecastFinish: '2028-03-31', actualStart: null, actualFinish: null, justification: '',
    hours: [{ year: 2026, proposal: 620, value: 620 }, { year: 2027, proposal: 1_900, value: 1_900 }, { year: 2028, proposal: 600, value: 600 }],
    materials: [{ year: 2026, proposal: 30_000, value: 30_000 }, { year: 2027, proposal: 39_750, value: 39_750 }],
    others: [{ year: 2026, proposal: 0, value: 0 }, { year: 2027, proposal: 0, value: 0 }, { year: 2028, proposal: 0, value: 0 }], reviewNote: null, history: [] }],
  ['PAF/WP-4', { status: 'Zwrócona', forecastStart: '2025-05-01', forecastFinish: '2027-06-30', actualStart: null, actualFinish: null, justification: 'bez zmian',
    hours: [{ year: 2026, proposal: 300, value: 280 }, { year: 2027, proposal: 120, value: 140 }], materials: [], reviewNote: 'SPI 0,87 – dodaj wyjaśnienie odchylenia',
    history: ['2026-11-20 10:12 · PZL\\anowak · Wysłana: ETC 420 h · materiały 0 PLN – bez zmian', '2026-11-21 08:40 · PZL\\finanse · Zwrócona: zwrócona do CAM-a – SPI 0,87 – dodaj wyjaśnienie odchylenia'] }],
  ['M28/WP-7', { status: 'Zatwierdzona', forecastStart: '2026-01-05', forecastFinish: '2027-03-31', actualStart: '2026-01-12', actualFinish: null, justification: '',
    hours: [{ year: 2026, proposal: 200, value: 200 }, { year: 2027, proposal: 80, value: 80 }], materials: [{ year: 2026, proposal: 5_000, value: 5_000 }], reviewNote: null,
    history: ['2026-11-18 14:02 · PZL\\anowak · Wysłana: ETC 280 h', '2026-11-19 09:00 · PZL\\finanse · Zatwierdzona: zatwierdzona'] }],
]);
const key = (p: string, w: string) => `${p}/${w}`;
const editable = (s: string) => s === 'Do zrobienia' || s === 'Szkic' || s === 'Zwrócona';
const tone = (s: string) => ({ 'Zwrócona': 'crit', 'Do zrobienia': 'warn', 'Szkic': 'stale', 'Wysłana': 'info' } as const)[s as 'Szkic'] ?? 'ok';
const sum = (l: CamLine[]) => l.reduce((a, x) => a + x.value, 0);

function row(w: Wp): CamWorkRow {
  const e = estimates.get(key(w.project, w.wp))!;
  return {
    project: w.project, wp: w.wp, status: e.status, tone: tone(e.status), name: w.name,
    code: `${w.wp} · ${w.project} · ${w.production ? 'produkcyjny (AHD)' : 'bez harmonogramu'}`,
    missing: e.status === 'Zatwierdzona' ? 'Daty ✓ · Godziny ✓ · Materiały ✓' : 'Daty · Godziny' + (e.materials.length ? ' · Materiały' : ' · materiały – brak w WP'),
    state: { 'Zwrócona': `Zwrócona 2026-11-21 (PZL\\finanse): ${e.reviewNote}`, 'Do zrobienia': 'Brak estymacji w tym cyklu – propozycja systemu do potwierdzenia albo zmiany.',
      'Szkic': 'Szkic zapisany 2026-11-24 09:15 – niewysłany.', 'Wysłana': 'Wysłana 2026-11-24 – czeka na analityka.' }[e.status as 'Szkic'] ?? 'Zatwierdzona 2026-11-19 (PZL\\finanse) – w EV.',
    etcHours: `${pl(sum(e.hours))} h`, etcMaterial: e.materials.length ? `${pl(sum(e.materials))} ${w.currency}` : '—',
    etcOther: e.others?.length ? `${pl(sum(e.others))} ${w.currency}` : '—',
    etcOverhead: e.overheads?.length ? `${pl(sum(e.overheads))} ${w.currency}` : '—', part: parts[key(w.project, w.wp)]?.part ?? null,
    action: { 'Zwrócona': 'Popraw', 'Do zrobienia': 'Uzupełnij', 'Szkic': 'Kontynuuj' }[e.status as 'Szkic'] ?? 'Podgląd',
    toDo: editable(e.status),
  };
}

function worklist(): CamWorklist {
  const rows = wps.map(row);
  const ready = rows.filter((r) => r.status === 'Wysłana' || r.status === 'Zatwierdzona').length;
  return { cam: '0412', cycleText, progressText: `${ready} z ${rows.length} WP gotowe (wysłane albo zatwierdzone)`, status: '', rows, canUseProgramCurrency: true, pending: [] };
}

function calc(w: Wp, d: { forecastFinish: string | null; hours: CamLine[]; materials: CamLine[]; others?: CamLine[]; overheads?: CamLine[]; invalidValues: boolean }): CamCalc {
  const hours = sum(d.hours);
  const labor = hours * w.rate;
  const material = sum(d.materials);
  const eac = w.acwp + labor + material + sum(d.overheads ?? []) + sum(d.others ?? []);
  const shifted = !!d.forecastFinish && d.forecastFinish > w.baselineFinish;
  const errors: string[] = [];
  if (d.invalidValues) errors.push('popraw wartości oznaczone w tabeli');
  const finishYear = d.forecastFinish ? Number(d.forecastFinish.slice(0, 4)) : null;
  const late = [...d.hours, ...d.materials].filter((l) => finishYear !== null && l.value > 0 && l.year > finishYear).map((l) => l.year);
  if (late.length) errors.push(`godziny albo materiały w roku po prognozowanym końcu (${[...new Set(late)].join(', ')})`);
  const tiles: SummaryTile[] = [
    { label: 'ETC godziny', value: `${pl(hours)} h`, tone: '' },
    { label: 'ETC robocizna', value: `${pl(labor)} ${w.currency}`, tone: '' },
    { label: 'ETC materiały', value: `${pl(material)} ${w.currency}`, tone: '' },
    { label: 'EAC WP (poniesione + ETC)', value: `${pl(eac)} ${w.currency}`, tone: '' },
    { label: `Wobec BAC ${pl(w.bac)}`, value: `${w.bac - eac > 0 ? '+' : ''}${pl(w.bac - eac)} ${w.currency}`, tone: w.bac - eac < 0 ? 'crit' : 'ok' },
  ];
  return {
    hourCosts: d.hours.map((l) => ({ year: l.year, rate: l.year > 2027 ? `${pl(w.rate, 2)} (z 2027)` : pl(w.rate, 2), fallback: l.year > 2027, cost: pl(l.value * w.rate) })),
    summary: tiles,
    finishNote: shifted ? `Koniec po baseline (${w.baselineFinish}) – podaj przyczynę w uzasadnieniu.` : 'Prognoza zgodna z baseline albo wcześniejsza.',
    finishShifted: shifted,
    justificationLabel: shifted || d.hours.some((l) => l.value !== (l.proposal ?? 0)) ? 'Uzasadnienie (opcjonalne; są zmiany względem propozycji – opis pomoże Finansom)' : 'Uzasadnienie (opcjonalne)',
    errors: errors.length ? `Do wysłania brakuje: ${errors.join('; ')}.` : '',
  };
}

function editor(w: Wp): CamEditor {
  const e = estimates.get(key(w.project, w.wp))!;
  return {
    project: w.project, wp: w.wp, title: w.name, subtitle: `${w.project} · ${w.wp} · ${w.production ? 'produkcyjny (AHD)' : 'bez harmonogramu'} · MPK 4100 · waluta ${w.currency}`,
    status: e.status, editable: editable(e.status), reviewNote: e.status === 'Zwrócona' ? e.reviewNote : null,
    context: [
      { label: 'BAC godziny', value: '6 400 h', tone: '' }, { label: 'Poniesione godziny', value: '3 980 h (62%)', tone: '' },
      { label: 'BAC materiały', value: '180 000 PLN', tone: '' }, { label: 'Poniesione materiały', value: '96 400 PLN', tone: '' },
      { label: 'Stawka MPK 4100', value: `2026: ${pl(w.rate, 2)} · 2027: 158,00`, tone: '' }, { label: 'Baseline', value: `2025-03-03 → ${w.baselineFinish}`, tone: '' },
      { label: 'Plan zleceń AHD (DATA_PLAN)', value: '2025-03-10 → 2028-02-28', tone: '' }, { label: 'Poprzednia zatwierdzona', value: '3 300 h · 72 000 PLN · cykl 2026-10', tone: '' },
    ],
    forecastStart: e.forecastStart, forecastFinish: e.forecastFinish, actualStart: e.actualStart, actualFinish: e.actualFinish, justification: e.justification,
    hours: e.hours, materials: e.materials, others: e.others ?? [], overheads: e.overheads ?? [],
    overheadSource: 'Brak propozycji (ETC MATERIAL OVERHEAD puste) – wpisz narzut materiałowy do poniesienia (rodzaj kosztu Materials Overhead).',
    otherSource: 'Brak propozycji (ETC OTHER puste) – wpisz inne koszty do poniesienia: poza pracą i materiałami (usługi, podróże, kooperacja).',
    part: parts[key(w.project, w.wp)]?.part ?? null, kinds: parts[key(w.project, w.wp)]?.kinds ?? ['hours', 'materials', 'overheads', 'others'],
    main: parts[key(w.project, w.wp)]?.main ?? true,
    hoursSource: w.production
      ? 'Propozycja: ETC z AHD (TECH_DO_PON ÷ produktywność IPT + DJK) według planowanego roku poniesienia (R); rok miniony – rok bieżący, operacje bez roku – rozłożone na dni robocze do prognozowanego końca.'
      : 'Propozycja: BAC godzin − poniesione, rozłożone na dni robocze do prognozowanego końca.',
    materialSource: 'Propozycja: BAC materiałów − poniesione, rozłożone do prognozowanego końca.',
    actualNote: 'W strukturze: start 2025-03-10, koniec — (wpisane w „Harmonogram i budżet” albo z produkcji). Puste pola – bez zmiany; podana data po zatwierdzeniu ETC przez Finanse trafia do struktury (Actual Start / Actual Koniec).',
    history: e.history,
    calc: calc(w, { ...e, invalidValues: false }),
  };
}

const find = (p: unknown) => {
  const r = p as { project: string; wp: string };
  const w = wps.find((x) => x.project === r.project && x.wp === r.wp);
  if (!w) throw new MockError('NotFound', `WP ${r.wp} (${r.project}) nie ma na liście zadań – odśwież.`);
  return w;
};

const result = (scope: CamScope): CamResults['data'] => {
  const f = scope === 'all' ? 1 : scope === 'labor' ? 0.7 : 0.3;
  const k = (v: number) => pl(v * f / 1000, 1);
  return {
    rows: [
      ...wps.map((w, i) => ({ program: w.project, wp: w.wp, name: w.name, finish: `${w.baselineFinish} → ${i === 0 ? '2028-03-31' : w.baselineFinish}`, finishShifted: i === 0,
        complete: `${55 + i * 10}%`, spent: `${60 + i * 12}%`, bac: k(w.bac), bcws: scope === 'all' ? k(w.bac * 0.6) : '—', bcwp: scope === 'all' ? k(w.bac * 0.55) : '—', acwp: k(w.acwp),
        cv: '-46,6', sv: '-43,0', cpi: ['0,93', '0,87', '1,02'][i]!, cpiTone: (['warn', 'crit', null] as const)[i]!, spi: ['0,94', '0,98', '1,01'][i]!, spiTone: (['warn', null, null] as const)[i]!,
        etc: k(w.bac * 0.45), eac: k(w.acwp + w.bac * 0.45), ieac: k(w.bac * 1.07), vac: i === 1 ? '-12,4' : '+8,0', vacNegative: i === 1, isTotal: false })),
      { program: 'Razem', wp: '3 WP', name: '', finish: '', finishShifted: false, complete: '58%', spent: '66%', bac: k(1_832_800), bcws: '—', bcwp: '—', acwp: k(1_201_860), cv: '-60,1',
        sv: '-55,0', cpi: '0,95', cpiTone: 'warn', spi: '0,95', spiTone: 'warn', etc: k(820_000), eac: k(2_021_860), ieac: k(1_930_000), vac: '-189,1', vacNegative: true, isTotal: true },
    ],
    tiles: [
      { label: 'BAC', value: `${k(1_832_800)} tys. PLN`, tone: '' }, { label: 'BCWP (EV)', value: k(1_008_040), tone: 'warn' }, { label: 'ACWP', value: k(1_201_860), tone: '' },
      { label: 'CPI', value: '0,95', tone: 'warn' }, { label: 'SPI', value: '0,95', tone: 'warn' }, { label: 'EAC', value: k(2_021_860), tone: '' },
      { label: 'VAC', value: '-189,1', tone: 'crit' }, { label: 'TCPI do EAC', value: '0,99', tone: '' },
    ],
    deviations: [
      { level: 'OSTRZEŻENIE', tone: 'warn', title: 'WP-1 (PAF) – CPI 0,93, SPI 0,94', text: 'Poniżej progu 0,95 – sprawdź estymację i prognozę końca.' },
      { level: 'WYJAŚNIJ', tone: 'crit', title: 'WP-4 (PAF) – CPI 0,87, SPI 0,98', text: 'Poniżej progu 0,90 – wyjaśnienie odchylenia (przyczyna, wpływ, działania) w uzasadnieniu estymacji.' },
    ],
    note: 'Kwoty w tys. PLN; wskaźniki z sum (nie średnie); ETC – zatwierdzone estymacje i ręczne ETC w „Harmonogram i budżet”, bez nich – z produkcji.'
      + (scope === 'all' ? '' : ' BCWS, BCWP i wskaźniki – tylko w zakresie „Razem” (metoda EV robocizny i materiałów osobno – O35).'),
  };
};

const progress = (): CamProgress => {
  const counts = (s: string) => wps.filter((w) => estimates.get(key(w.project, w.wp))!.status === s).length;
  const all = { required: 3, approved: counts('Zatwierdzona'), sent: counts('Wysłana'), atCam: counts('Szkic') + counts('Zwrócona'), missing: counts('Do zrobienia') };
  const pct = (a: number, r: number) => `${Math.round((a * 100) / r)}%`;
  return {
    byProgram: [
      { name: 'M28', required: 1, approved: 1, sent: 0, atCam: 0, missing: 0, percent: '100%', tone: 'ok' },
      { name: 'PAF', required: 2, approved: 0, sent: counts('Wysłana'), atCam: all.atCam, missing: all.missing, percent: '0%', tone: 'crit' },
      { name: 'Razem', ...all, percent: pct(all.approved, 3), tone: all.approved * 2 >= 3 ? 'warn' : 'crit' },
    ],
    byCam: [{ name: 'Anna Nowak (0412)', ...all, percent: pct(all.approved, 3), tone: 'crit' }],
    summary: `Wszystkie programy, cykl 2026-11: zatwierdzone ${all.approved} z 3 wymaganych · wysłane ${all.sent} · u CAM-a ${all.atCam} · brak ${all.missing} · termin 2026-11-27. Decyzje (zatwierdź, zwróć, otwórz ponownie) – etap „Estymacje CAM” w przebiegu programu.`,
  };
};

// Zadania WP ze struktury (rozdz. 4.2b): WP-1 – trzy zadania wiersza WP i jedno pod wierszem P1S w jego wnętrzu.
const tasks = new Map<string, CamTask[]>([
  ['PAF/WP-1', [
    { taskId: 101, version: 1, parentId: 'po:11', parent: 'Montaż kadłuba', onWp: true, name: 'Dokumentacja technologiczna', weight: 20, percentComplete: 100,
      baselineStart: '2025-03-03', baselineFinish: '2025-06-30', actualStart: '2025-03-10', actualFinish: '2025-07-04' },
    { taskId: 102, version: 1, parentId: 'po:11', parent: 'Montaż kadłuba', onWp: true, name: 'Montaż sekcji', weight: 50, percentComplete: 40,
      baselineStart: '2025-07-01', baselineFinish: '2027-06-30', actualStart: '2025-07-14', actualFinish: null },
    { taskId: 103, version: 1, parentId: 'po:11', parent: 'Montaż kadłuba', onWp: true, name: 'Odbiór jakościowy', weight: 30, percentComplete: 0,
      baselineStart: null, baselineFinish: null, actualStart: null, actualFinish: null },
    { taskId: 104, version: 2, parentId: 'p1s:AC-CAB.6.38', parent: 'AC-CAB.6.38 Kabina', onWp: false, name: 'Kontrola szczelności', weight: 100, percentComplete: 0,
      baselineStart: null, baselineFinish: null, actualStart: null, actualFinish: null },
  ]],
]);

export const camMocks: Record<string, MockHandler> = {
  'Cam.Get': () => ({ available: true, message: '', cams: [{ code: '0412', label: 'Anna Nowak (0412)' }, { code: '0577', label: 'Jan Kowalski (0577)' }], cycleText }),
  'Cam.Load': (p) => ((p as { cam: string }).cam === '0577' ? { ...worklist(), cam: '0577', rows: [], progressText: '0 z 0 WP gotowe (wysłane albo zatwierdzone) · ', status: 'Jan Kowalski (0577) nie ma WP w programach.' } : worklist()),
  'Cam.LoadProgram': () => worklist(),
  'Cam.Worklist': () => worklist(),
  'Cam.Results': (p) => {
    const r = p as { scope: CamScope; currency: CamResults['currency'] | null };
    return { scope: r.scope, currency: r.currency ?? 'program', canUseProgramCurrency: true, data: result(r.scope) } satisfies CamResults;
  },
  'Cam.Open': (p) => editor(find(p)),
  'Cam.Calculate': (p) => calc(find(p), (p as { draft: CamDraft }).draft),
  'Cam.Save': (p) => {
    const w = find(p);
    const { draft, submit } = p as { draft: CamDraft; submit: boolean };
    const e = estimates.get(key(w.project, w.wp))!;
    if (!editable(e.status)) return { ok: false, message: `Estymacja jest ${e.status.toLowerCase()} – edycja zablokowana do decyzji analityka.`, editor: null };
    if (draft.invalidValues) return { ok: false, message: 'Nie zapisano – popraw wartości oznaczone w tabeli.', editor: null };
    const c = calc(w, draft);
    if (submit && c.errors) return { ok: false, message: `Nie wysłano – uzupełnij: ${c.errors.replace('Do wysłania brakuje: ', '').replace(/\.$/, '')}.`, editor: null };
    const status = submit ? 'Wysłana' : 'Szkic';
    estimates.set(key(w.project, w.wp), {
      ...e, ...draft, justification: draft.justification ?? '', status, reviewNote: e.reviewNote,
      history: [...e.history, `2026-11-24 09:15 · PZL\\anowak · ${status}: ETC ${pl(sum(draft.hours))} h · materiały ${pl(sum(draft.materials))} ${w.currency}${draft.justification ? ` – ${draft.justification}` : ''}`],
    });
    return { ok: true, message: submit ? 'Wysłano do zatwierdzenia (2026-11-24 09:15).' : 'Szkic zapisany (09:15).', editor: editor(w) };
  },
  'Cam.Tasks': (p) => {
    const w = find(p);
    return { tasks: tasks.get(key(w.project, w.wp)) ?? [], bacHours: 6_400 };
  },
  'Cam.SaveTasks': (p) => {
    const w = find(p);
    const list = tasks.get(key(w.project, w.wp)) ?? [];
    const changes = (p as { tasks: CamTaskProgress[] }).tasks;
    const stale = changes.find((c) => list.find((t) => t.taskId === c.taskId)?.version !== c.version);
    if (stale) return { ok: false, message: 'Nie zapisano postępu zadań: zadanie zmienił PZL\\finanse – odśwież zadania.', view: null };
    const next = list.map((t) => {
      const c = changes.find((x) => x.taskId === t.taskId);
      return c ? { ...t, ...c, version: t.version + 1 } : t;
    });
    tasks.set(key(w.project, w.wp), next);
    return { ok: true, message: `Zapisano postęp zadań WP ${w.wp}.`, view: { tasks: next, bacHours: 6_400 } };
  },
  'Cam.Progress': () => progress(),
};
