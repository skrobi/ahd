import type { RunCam, RunCamItem, RunDetails, RunResultRow, RunRule } from '../contracts/runDetails';
import { MockError, type MockHandler } from './mockTransport';

// Atrapa szczegółów przebiegu (Runs.*): macierz kontroli, wyniki reguł wiersz po wierszu, linie ACTUALS, dziennik, estymacje CAM
// (BH-KITS – etap „Zatwierdzenie ETC” czeka), „Otwórz zamknięcie” (uruchomienie 1109 – zamknięcie okresu 2026/10, zamrożone).
type P = { project: string; pinId?: number | null; stepNo?: number | null; rule?: string; row?: number | null; check?: string };

const ago = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();

const details = (p: P): RunDetails => {
  const frozen = p.pinId === 1109;
  return {
    pinId: p.pinId ?? 1004,
    assigned: 'Przebieg: „STD-TYG” (6 etapów) – domyślny dla typu programu; wybór – Konfiguracja → Parametry programu → Przebieg.',
    definition: `2026-T48 #${p.pinId ? p.pinId - 1000 : 4} – zatrzymany – błąd; definicja „STD-TYG” (6 etapów)`,
    scope: 'Uruchomienie 2026-T48 #4: bieżący okres 2026/11, okresy zamknięte przed 2026/11; porównanie z 2026-T47 #3',
    pinChanges: p.pinId ? null : 'Od przypięcia uruchomienia 2026-T48 #4 (2026-12-01 08:12): nowe pliki ACTUALS: ACTUALS_2026_11_W49.xlsx (import 2026-12-02 07:40). Przebieg liczy na przypiętym stanie (reguły walidacji czytają słowniki przy wykonaniu etapu – „Wykonaj ponownie”); nowe pliki ACTUALS – „Nowy przebieg”.',
    steps: [
      { no: 3, gate: 'WARNING – przepuszcza', description: 'Reguły walidacji danych programu' },
      { no: 5, gate: 'zatwierdzenie ręczne', description: 'Finanse potwierdzają ACTUALS okresu' },
      { no: 6, gate: 'zatwierdzenie ręczne', description: 'Estymacje CAM – decyzje Finansów' },
    ],
    log: [
      { at: ago(20), user: 'PZL\\anowak', message: 'Start przebiegu 2026-T48 #4' },
      { at: ago(19.95), user: 'PZL\\anowak', message: 'Etap 1 „Weryfikacja programu” – zakończony (parametry programu kompletne)' },
      { at: ago(19.9), user: 'PZL\\anowak', message: 'Etap 2 „Import źródeł” – zakończony (3 pliki)' },
      { at: ago(19.8), user: 'PZL\\anowak', message: 'Etap 4 „Walidacja danych” – błąd: 3 ERROR, 2 WARNING' },
    ],
    matrixColumns: [
      { pinId: 1109, label: 'T44 #9', detail: '2026-T44 #9, zamknięcie okresu 2026/10' },
      { pinId: 1003, label: 'T48 #3', detail: '2026-T48 #3 – zakończony z ostrzeżeniami' },
      { pinId: 1004, label: 'T48 #4', detail: '2026-T48 #4 – zatrzymany – błąd' },
    ],
    matrix: [
      { check: 'Import', cells: [{ pinId: 1109, level: 'ok', text: 'OK' }, { pinId: 1003, level: 'ok', text: 'OK' }, { pinId: 1004, level: 'ok', text: 'OK' }] },
      { check: 'Koszt bez WP', cells: [{ pinId: 1109, level: null, text: '–' }, { pinId: 1003, level: 'error', text: '1 ERROR' }, { pinId: 1004, level: 'error', text: '2 ERROR' }] },
      { check: 'Kurs CAS', cells: [{ pinId: 1109, level: 'ok', text: 'OK' }, { pinId: 1003, level: 'ok', text: 'OK' }, { pinId: 1004, level: 'error', text: '1 ERROR' }] },
      { check: 'Data spoza okresu', cells: [{ pinId: 1109, level: 'warning', text: '1 WARNING' }, { pinId: 1003, level: 'warning', text: '1 WARNING' }, { pinId: 1004, level: 'warning', text: '2 WARNING' }] },
      { check: 'Koszt na zamkniętym WP', cells: [{ pinId: 1109, level: 'info', text: '2 INFO' }, { pinId: 1003, level: 'ok', text: 'OK' }, { pinId: 1004, level: 'ok', text: 'OK' }] },
    ],
    canReopen: frozen,
    frozenText: frozen ? 'Okres 2026/10 zamknięty 2026-11-03 16:20 (PZL\\jkowalski) – przebieg 2026-T44 tylko do odczytu; zmiany po „Otwórz zamknięcie” z komentarzem' : '',
  };
};

const rows: RunResultRow[] = [
  { index: 0, level: 'ERROR', problem: 'Koszt bez WP', hint: 'Zaznacz WP w strukturze programu albo dopisz element w słowniku „WP i CAM”.', values: ['M28-0201.4', '51105550', '48 250,00'],
    changes: { kind: null, wbsElements: ['M28-0201.4'], costElement: null, pinId: 1004, scope: 'Koszt bez WP: element WBS M28-0201.4' }, fix: { dictionary: 'WP i CAM', filter: 'M28-0201.4' } },
  { index: 1, level: 'ERROR', problem: 'Nowy element z ACTUALS', hint: null, values: ['M28-0101.5', '51105560', '12 400,00'],
    changes: { kind: null, wbsElements: ['M28-0101.5'], costElement: null, pinId: 1004, scope: 'Koszt bez WP: element WBS M28-0101.5' }, fix: { dictionary: 'Kalendarz', filter: null } },
];

const rule = (p: P): RunRule => ({
  name: p.rule ?? 'Koszt bez WP',
  context: 'Koszty ACTUALS na elementach WBS programu, które nie należą do żadnego pakietu pracy (WP).',
  data: 'Dane: run.Balance – dane ACTUALS przypięte w uruchomieniu; WP i CAM – słownik programu',
  scope: details(p).scope,
  columns: ['ElementWBS', 'CostElement', 'Kwota'],
  numeric: ['Kwota'],
  rows: p.rule === 'Koszt bez WP' || !p.rule ? rows : [{ ...rows[0]!, problem: 'Linia po końcu tygodnia', level: 'WARNING', changes: null, fix: null }],
  commonHint: null,
});

const camItems = (): RunCamItem[] => [
  { wp: 'BH-K.2.1', name: 'Montaż wiązek', cam: 'Jan Kowalski', required: true, status: 'Wysłana', tone: 'info', etcHours: 120, material: 18000, currency: 'PLN', finish: '2027-02-28', submitted: '2026-12-01 10:20 · PZL\\jkowalski', reviewed: '', note: 'Opóźnienie dostaw', version: '2026-12-01T10:20:00+00:00', part: 'godziny, inne koszty', other: 2500, materialOverhead: null },
  { wp: 'BH-K.2.1', name: 'Montaż wiązek', cam: 'Ewa Zielińska', required: true, status: 'Do uzupełnienia', tone: 'warn', etcHours: null, material: null, currency: 'PLN', finish: null, submitted: '', reviewed: '', note: '', version: null, part: 'materiały', other: null, materialOverhead: null },
  { wp: 'BH-K.2.4', name: 'Testy funkcjonalne', cam: 'Anna Nowak', required: true, status: 'Do uzupełnienia', tone: 'warn', etcHours: null, material: null, currency: 'PLN', finish: null, submitted: '', reviewed: '', note: '', version: null, part: null, other: null, materialOverhead: null },
  { wp: 'BH-K.1.2', name: 'Dokumentacja', cam: 'Piotr Wiśniewski', required: true, status: 'Zatwierdzona', tone: 'ok', etcHours: 16, material: 0, currency: 'PLN', finish: '2026-12-20', submitted: '2026-11-28 09:00 · PZL\\pwisniewski', reviewed: '2026-11-29 12:00 · PZL\\fin', note: '', version: '2026-11-29T12:00:00+00:00', part: null, other: null, materialOverhead: null },
  { wp: 'BH-K.3.0', name: 'Rezerwa', cam: 'Anna Nowak', required: false, status: 'Szkic', tone: 'warn', etcHours: 4, material: 0, currency: 'PLN', finish: null, submitted: '', reviewed: '', note: '', version: '2026-11-30T08:00:00+00:00', part: null, other: null, materialOverhead: null },
];
let cam = camItems();

const camView = (message = ''): RunCam => {
  const req = cam.filter((i) => i.required);
  const count = (s: string) => req.filter((i) => i.status === s).length;
  return {
    cycle: '2026-11',
    summary: `Estymacje CAM 2026-11: zatwierdzone ${count('Zatwierdzona')} z ${req.length} wymaganych · wysłane ${count('Wysłana')} · u CAM-a ${count('Zwrócona') + count('Szkic')} · brak ${count('Do uzupełnienia')} · termin 2026-12-04`,
    editable: true,
    required: req.length,
    approved: count('Zatwierdzona'),
    sent: count('Wysłana'),
    atCam: count('Zwrócona') + count('Szkic'),
    missing: count('Do uzupełnienia'),
    message,
    items: cam,
    notify: {
      title: 'Powiadomienia CAM – cykl 2026-11',
      canResend: true,
      rows: [{ when: '2026-12-01 07:00 · PZL\\svc', cam: 'Anna Nowak', email: 'anowak@example.com', result: 'wysłano', tone: 'ok', wps: 'BH-K.2.4', message: '' }],
      message,
    },
  };
};

export const runDetailsMocks: Record<string, MockHandler> = {
  'Runs.Details': (params) => details(params as P),
  'Runs.Cell': (params) => {
    const p = params as P;
    return {
      title: `${p.check} – uruchomienie ${p.pinId}`,
      issues: p.check === 'Koszt bez WP'
        ? rows.map((r, i) => ({ id: i + 1, level: r.level, check: p.check, element: r.values[0], message: r.problem, amount: i === 0 ? 48250 : 12400, changes: r.changes, fix: r.fix }))
        : [{ id: 9, level: 'OK', check: p.check, element: null, message: 'Reguła bez wyników', amount: null, changes: null, fix: null }],
    };
  },
  'Runs.StepResults': () => [
    { name: 'Koszt bez WP', level: 'error', levelText: 'ERROR', problems: 2 },
    { name: 'Kurs CAS', level: 'error', levelText: 'ERROR', problems: 1 },
    { name: 'Data spoza okresu', level: 'warning', levelText: 'WARNING', problems: 2 },
    { name: 'Koszt na zamkniętym WP', level: 'ok', levelText: 'OK', problems: 0 },
  ],
  'Runs.Rule': (params) => rule(params as P),
  'Runs.Lines': (params) => {
    const p = params as P;
    const wbs = rows[p.row ?? 0]?.values[0] ?? 'M28-0201.4';
    return {
      title: `Linie ACTUALS – ElementWBS = ${wbs}: 3 linii, suma 48 250,00`,
      lines: [32000, 12000, 4250].map((amount, i) => ({
        wbsElement: wbs, costElement: '51105550', period: '2026/11', createdOn: '2026-11-1' + i, costElementName: 'Usługi obce', name: 'Montaż', partner: 'DOST-1',
        purchaseOrder: '45000123' + i, invoice: 'FV/11/' + i, order: null, quantity: null, amount, fileName: 'ACTUALS_2026_11.xlsx', rowNumber: 120 + i,
      })),
    };
  },
  'Runs.Export': (params) => ({ done: true, message: `Zapisano ${(params as P).project}_wynik.xlsx (atrapa).`, path: 'C:\\temp\\wynik.xlsx' }),
  'Runs.Reopen': (params) => {
    const p = params as P & { comment: string };
    if (!p.comment.trim()) throw new MockError('InvalidParams', 'Podaj komentarz – dlaczego otwierasz zamknięcie okresu.');
    return { started: true, message: 'Otwieranie zamknięcia okresu 2026/10 (atrapa).' };
  },
  'Runs.Cam': () => camView(),
  'Runs.CamDecision': (params) => {
    const p = params as P & { wp: string; decision: string; note: string | null; cam: string | null };
    const item = cam.find((i) => i.wp === p.wp && (p.cam === null || i.cam === p.cam));
    if (!item) throw new MockError('NotFound', `Nie ma estymacji WP ${p.wp}.`);
    const status = p.decision === 'approve' || p.decision === 'correct' ? 'Zatwierdzona' : 'Zwrócona';
    cam = cam.map((i) => (i === item ? { ...i, status, tone: status === 'Zatwierdzona' ? 'ok' : 'crit', note: p.note ? `uwaga: ${p.note}` : i.note, reviewed: 'teraz · Ty' } : i));
    return camView(
      p.decision === 'approve' ? `Zatwierdzono estymację WP ${p.wp}.`
        : p.decision === 'correct' ? `Estymacja WP ${p.wp}: poprawiona przez Finanse i zatwierdzona.`
        : `Zwrócono estymację WP ${p.wp} do CAM-a.`,
    );
  },
  'Runs.CamResend': () => camView('Wysłano ponownie: 1 z 1.'),
  'Runs.CamDetail': (params) => {
    const p = params as P & { wp: string; cam: string | null };
    const item = cam.find((i) => i.wp === p.wp && (p.cam === null || i.cam === p.cam));
    if (!item) throw new MockError('NotFound', `Nie ma estymacji WP ${p.wp}.`);
    const saved = item.status !== 'Do uzupełnienia';
    return {
      wp: item.wp, name: item.name, cam: item.cam, part: item.part, status: item.status, currency: item.currency,
      lines: saved
        ? [
            { kind: 'H', label: 'Godziny ETC', year: 2026, proposal: 400, value: 420 },
            { kind: 'H', label: 'Godziny ETC', year: 2027, proposal: 800, value: 760 },
            { kind: 'M', label: 'Materiały', year: 2026, proposal: 12000, value: 12000 },
          ]
        : [],
      forecast: saved ? '2026-03-01 – 2027-06-30' : '',
      justification: saved ? 'Opóźnienie dostaw odkuwek.' : '',
      history: saved
        ? [
            { when: '2026-11-25 10:12', by: 'PZL\\anowak', status: 'Wysłana', summary: 'ETC 1 200 → 1 180 h', comment: 'Opóźnienie dostaw odkuwek.' },
            { when: '2026-11-24 15:40', by: 'PZL\\anowak', status: 'Szkic', summary: 'ETC 1 200 h · materiały 12 000 PLN', comment: '' },
          ]
        : [],
      canCorrect: saved && (item.status === 'Wysłana' || item.status === 'Zatwierdzona'),
      version: item.version,
    };
  },
  'Runs.CamNewRound': (params) => {
    const p = params as P & { comment: string };
    if (p.comment.trim().length < 10) throw new MockError('InvalidParams', 'Podaj komentarz dla CAM-ów – po co nowa runda (min. 10 znaków).');
    const back = cam.filter((i) => i.status === 'Wysłana' || i.status === 'Zatwierdzona').length;
    cam = cam.map((i) => (i.status === 'Wysłana' || i.status === 'Zatwierdzona' ? { ...i, status: 'Zwrócona', tone: 'crit', note: `uwaga: ${p.comment}` } : i));
    return camView(`Nowa runda: do CAM-ów wróciło ${back} estymacji. Powiadomienia e-mail: wysłane 1 z 1.`);
  },
  'Projects.FixTarget': (params) => {
    const d = (params as { dictionary: string }).dictionary;
    if (d === 'WP i CAM') return { scope: 'program', dictionary: 'wp-cam', tab: 'dictionaries' };
    if (d === 'Kalendarz') return { scope: 'global', dictionary: 'calendar', tab: null };
    throw new MockError('NotFound', `Nie ma słownika „${d}”.`);
  },
};
