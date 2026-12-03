import type { RunPin, RunProblem, RunScreen, RunStep } from '../contracts/runs';
import { programParamsMissing } from './dictionariesMocks';
import { MockError, type MockHandler } from './mockTransport';

// Atrapa zakładki Przebieg: scenariusze programów (M28 – stoi na błędach walidacji, BH-KITS – czeka na zatwierdzenie ETC, S70 – w toku,
// S70-ENG – z ostrzeżeniami, W3A – bez problemów, MRO-2026 – odrzucony w etapie 1 (brak parametrów programu), R44-PL – bez przebiegów).
// Etap 1 „Weryfikacja programu” sprawdza słowniki programu z atrapy słowników (źródła danych, zestaw walutowy ACTUALS). Akcje symulują przebieg w tle: etapy po kolei
// (zdarzenia Projects.RunProgress), zatrzymanie na etapie zatwierdzenia, na końcu Projects.RunFinished.
type Run = { pin: RunPin; steps: RunStep[]; problems: RunProblem[] };
type Program = { runs: Run[]; running: boolean; progress: string | null };

const VERIFY = 'Weryfikacja programu';
// Błędów tych etapów nie można zaakceptować – przebieg odrzucony (C#: RunActions.Rejects).
const REJECTS = [VERIFY, 'Import źródeł'];
const ago = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();
const DEF: Array<[string, string]> = [
  ['Weryfikacja programu', VERIFY],
  ['Import źródeł', 'Import źródeł'],
  ['Przypięcie stanu', 'Przypięcie stanu'],
  ['Walidacja danych', 'Kontrole'],
  ['Łączenie źródeł', 'Łączenie źródeł'],
  ['Zatwierdzenie ACTUALS', 'Zatwierdzenie ACTUALS'],
  ['Zatwierdzenie ETC', 'Zatwierdzenie ETC'],
];
const step = (no: number, status: string, errors = 0, warnings = 0, comment: string | null = null): RunStep => ({
  no, name: DEF[no - 1]![0], action: DEF[no - 1]![1], status, startedAt: status === 'Oczekuje' ? null : ago(1), finishedAt: ['Zakończony', 'Błąd', 'Wymaga akcji'].includes(status) ? ago(0.9) : null,
  actedBy: status === 'Oczekuje' ? null : 'PZL\\anowak', errors, warnings, comment, canConfirm: false, canRerun: false,
});
const pin = (pinNo: number, status: string, h: number, errors: number, warnings: number, summary: string, week = '2026-T48', period = '2026/11'): RunPin => ({
  pinId: 1000 + pinNo + (week === '2026-T48' ? 0 : 100), code: week, pinNo, status, startedAt: ago(h + 0.3), startedBy: 'PZL\\anowak', finishedAt: status === 'w toku' ? null : ago(h), errors, warnings, summary,
  period, isClosingWeek: week !== '2026-T48', isFrozen: false, frozenText: '', isLatest: false, isPeriodClose: week !== '2026-T48',
});
const done = (n: number) => Array.from({ length: n }, (_, i) => step(i + 1, 'Zakończony'));
const waiting = (from: number) => DEF.slice(from - 1).map((_, i) => step(from + i, 'Oczekuje'));

const m28Problems: RunProblem[] = [
  { stepNo: 4, check: 'Koszt bez WP', level: 'error', element: 'M28-0201.4', message: 'Koszt elementu nie trafia do żadnego pakietu pracy (WP) – zaznacz WP w strukturze albo przenieś element.', amount: 48250 },
  { stepNo: 4, check: 'Koszt bez WP', level: 'error', element: 'M28-0101.5', message: 'Nowy element z ACTUALS – nie ma go w strukturze programu.', amount: 12400 },
  { stepNo: 4, check: 'Kurs CAS', level: 'error', element: '2026/11', message: 'Brak kursu CAS na okres 2026/11 – koszt w walucie projektu nie może zostać przeliczony.', amount: null },
  { stepNo: 4, check: 'Data spoza okresu', level: 'warning', element: 'M28-0102.1', message: 'Linia kosztu z datą księgowania po końcu tygodnia przebiegu.', amount: 830 },
  { stepNo: 4, check: 'Data spoza okresu', level: 'warning', element: 'M28-0102.2', message: 'Linia kosztu z datą księgowania po końcu tygodnia przebiegu.', amount: 1210 },
  { stepNo: 3, check: 'Zmiana po przypięciu', level: 'warning', element: 'ACTUALS', message: 'Po przypięciu stanu zaimportowano nowszy plik ACTUALS – kolejne uruchomienie weźmie nowe dane.', amount: null },
];

/** Problemy etapu Weryfikacja programu (C#: RunService.VerifyStep) – braki w słownikach programu. */
const verifyProblems = (code: string): RunProblem[] =>
  programParamsMissing(code).map((m) => ({ stepNo: 1, check: VERIFY, level: 'error', element: m.element, message: m.message, amount: null }));

function scenario(code: string): Program {
  const p = (runs: Run[], running = false, progress: string | null = null): Program => ({ runs, running, progress });
  switch (code) {
    case 'M28':
      return p([
        { pin: pin(4, 'zatrzymany – błąd', 20, 3, 3, 'zatrzymany – błąd: etap 4 „Walidacja danych” – błąd; błędy 3, ostrzeżenia 3'), steps: [...done(2), step(3, 'Zakończony', 0, 1), step(4, 'Błąd', 3, 2), ...waiting(5)], problems: m28Problems },
        { pin: pin(3, 'zakończony z ostrzeżeniami', 190, 0, 1, 'zakończony z ostrzeżeniami: wszystkie etapy (7) zakończone'), steps: [...done(6), step(7, 'Zakończony', 0, 1, '2026-11-24 PZL\\jkowalski – estymacje CAM zaakceptowane: brakuje 1 WP, CAM na urlopie')], problems: [
          { stepNo: 4, check: 'Koszt bez WP', level: 'error', element: 'M28-0201.4', message: 'Koszt elementu nie trafia do żadnego pakietu pracy (WP).', amount: 31700 },
          { stepNo: 4, check: 'Data spoza okresu', level: 'warning', element: 'M28-0102.1', message: 'Linia kosztu z datą księgowania po końcu tygodnia przebiegu.', amount: 830 },
          { stepNo: 7, check: 'Estymacje CAM', level: 'warning', element: 'AC-CAB.7.10', message: 'WP bez zatwierdzonej estymacji ETC.', amount: null },
        ] },
        { pin: pin(9, 'zakończony z ostrzeżeniami', 720, 0, 2, 'zamknięcie okresu 2026/10', '2026-T44', '2026/10'), steps: done(7), problems: [
          { stepNo: 4, check: 'Data spoza okresu', level: 'warning', element: 'M28-0099.2', message: 'Linia kosztu z datą księgowania po końcu tygodnia przebiegu.', amount: 4100 },
          { stepNo: 7, check: 'Estymacje CAM', level: 'warning', element: 'AC-CAB.7.10', message: 'WP bez zatwierdzonej estymacji ETC.', amount: null },
        ] },
      ]);
    case 'BH-KITS':
      return p([{ pin: pin(3, 'wymaga akcji', 5, 0, 1, 'wymaga akcji: etap 7 „Zatwierdzenie ETC”'), steps: [...done(6), step(7, 'Wymaga akcji', 0, 1)], problems: [{ stepNo: 7, check: 'Estymacje CAM', level: 'warning', element: 'BH-K.2.4', message: 'CAM nie przesłał estymacji ETC w tym cyklu.', amount: null }] }]);
    case 'S70':
      return p([{ pin: pin(2, 'w toku', 0.05, 0, 0, ''), steps: [...done(3), step(4, 'W toku'), ...waiting(5)], problems: [] }], true, 'Etap 4 „Walidacja danych” – reguła 7 z 12…');
    case 'S70-ENG':
      return p([{ pin: pin(7, 'zakończony z ostrzeżeniami', 30, 0, 2, ''), steps: [...done(4), step(5, 'Zakończony', 0, 2, '2026-12-01 PZL\\anowak – potwierdzony: znane rozliczenie, wyjaśnione z Finansami'), ...done(7).slice(5)], problems: [
        { stepNo: 5, check: 'Koszt bez przypisania', level: 'warning', element: 'S70E-1.9', message: 'Koszt elementu bez CAM – Kontynuowano bez tego elementu.', amount: 2300 },
        { stepNo: 5, check: 'Koszt bez przypisania', level: 'warning', element: 'S70E-1.10', message: 'Koszt elementu bez CAM – Kontynuowano bez tego elementu.', amount: 410 },
      ] }]);
    case 'R44-PL':
      return p([]);
    case 'MRO-2026':
      return p([{ pin: pin(1, 'zatrzymany – błąd', 3, 2, 0, 'Przebieg odrzucony – program nie ma 2 wymaganych parametrów'), steps: [step(1, 'Błąd', 2, 0), ...waiting(2)], problems: verifyProblems(code) }]);
    default:
      return p([{ pin: pin(12, 'zakończony', 52, 0, 0, ''), steps: done(7), problems: [] }]);
  }
}

const store = new Map<string, Program>();
const program = (code: string) => {
  if (!store.has(code)) store.set(code, scenario(code));
  return store.get(code)!;
};
const APPROVALS = ['Zatwierdzenie ACTUALS', 'Zatwierdzenie ETC', 'Zatwierdzenie'];

const key = (p: RunProblem) => `${p.check}|${p.level}|${p.element?.trim() || p.message}`;
const total = (list: RunProblem[]) => (list.some((p) => p.amount != null) ? list.reduce((a, p) => a + (p.amount ?? 0), 0) : null);

/** Porównanie jak RunApi.Compare (C#): oznaczenie problemów, kontrole było → jest, rozwiązane. */
function compare(now: RunProblem[], base: Run | undefined, latest: Run | undefined): Pick<RunScreen, 'problems' | 'comparison'> {
  if (!base) return { problems: now.map((p) => ({ ...p, change: null })), comparison: null };
  const old = new Map<string, number>();
  base.problems.forEach((p) => old.set(key(p), (old.get(key(p)) ?? 0) + (p.amount ?? 0)));
  const keys = new Set(now.map(key));
  const problems = now.map((p) => {
    const b = old.get(key(p));
    const change = b === undefined ? 'new' : b === (p.amount ?? 0) ? 'same' : 'changed';
    return { ...p, change, before: change === 'changed' ? b : null } as RunProblem;
  });
  const resolved = base.problems.filter((p) => !keys.has(key(p)));
  const checks = [...new Set([...now, ...base.problems].map((p) => `${p.check}|${p.level}`))].map((c) => {
    const n = now.filter((p) => `${p.check}|${p.level}` === c);
    const b = base.problems.filter((p) => `${p.check}|${p.level}` === c);
    const first = n[0] ?? b[0]!;
    return { check: first.check, level: first.level, stepNo: first.stepNo, now: n.length, before: b.length, new: problems.filter((p) => `${p.check}|${p.level}` === c && p.change === 'new').length,
      resolved: resolved.filter((p) => `${p.check}|${p.level}` === c).length, amountNow: total(n), amountBefore: total(b) };
  }).sort((a, b) => (a.level === b.level ? b.now - a.now : a.level === 'error' ? -1 : 1));
  return {
    problems,
    comparison: { base: { ...base.pin, isLatest: base === latest }, checks, resolved, new: problems.filter((p) => p.change === 'new').length,
      same: problems.filter((p) => p.change === 'same').length, changed: problems.filter((p) => p.change === 'changed').length, resolvedCount: resolved.length },
  };
}

function view(code: string, pinId?: number | null, comparePinId?: number | null): RunScreen {
  const pg = program(code);
  const latest = pg.runs[0];
  const run = pinId ? pg.runs.find((r) => r.pin.pinId === pinId) : latest;
  if (pinId && !run) throw new MockError('NotFound', 'Nie ma takiego uruchomienia przebiegu programu.');
  const act = !!run && run === latest && !pg.running && !run.pin.isFrozen;
  const earlier = run ? pg.runs.slice(pg.runs.indexOf(run) + 1).filter((r) => r.pin.status !== 'w toku') : [];
  const base = comparePinId === 0 ? undefined : comparePinId ? earlier.find((r) => r.pin.pinId === comparePinId) : earlier[0];
  if (comparePinId && !base) throw new MockError('NotFound', 'Nie ma takiego uruchomienia do porównania.');
  const first = run?.steps.find((s) => s.status !== 'Zakończony');
  const steps = (run?.steps ?? []).map((s) => ({
    ...s,
    canConfirm: act && (s.status === 'Wymaga akcji' || (s.status === 'Błąd' && !REJECTS.includes(s.action))),
    canRerun: act && s.status !== 'W toku' && s.status !== 'Oczekuje' && run!.steps.filter((x) => x.no < s.no).every((x) => x.status === 'Zakończony'),
  }));
  return {
    code, available: true, running: pg.running, progress: pg.running ? pg.progress : null,
    pins: pg.runs.map((r) => ({ ...r.pin, isLatest: r === latest })), pin: run ? { ...run.pin, isLatest: run === latest } : null,
    steps, canStart: !pg.running, problemTotal: run?.problems.length ?? 0,
    compareOptions: earlier.map((r) => ({ ...r.pin, isLatest: false })),
    currencySets: [{ value: 'ValueObjCrcy', label: 'ObjectCurrency / ValueObjCrcy – waluta obiektu (PLN)' }, { value: 'ValueRepCur', label: 'ReportCurrency / ValueRepCur – waluta raportu' }],
    ...compare(run?.problems ?? [], base, latest),
    canContinue: act && !!first && ['Do wykonania', 'Oczekuje', 'Nieaktualny'].includes(first.status),
  };
}

const status = (steps: RunStep[]) =>
  steps.some((s) => s.status === 'Błąd') ? 'zatrzymany – błąd' : steps.some((s) => s.status === 'Wymaga akcji') ? 'wymaga akcji'
  : steps.some((s) => s.errors) ? 'zakończony z błędami' : steps.some((s) => s.warnings) ? 'zakończony z ostrzeżeniami' : 'zakończony';

/** Symulacja przebiegu w tle od etapu `from`: etapy po kolei, zatrzymanie na zatwierdzeniu. */
function advance(code: string, run: Run, from: number, emit: (e: string, p: unknown) => void) {
  const pg = program(code);
  pg.running = true;
  run.pin.status = 'w toku';
  const next = (no: number) => {
    const s = run.steps.find((x) => x.no === no);
    if (!s) return finish();
    s.status = 'W toku';
    pg.progress = `Etap ${no} „${s.name}”…`;
    emit('Projects.RunProgress', { code, text: pg.progress });
    setTimeout(() => {
      s.finishedAt = new Date().toISOString();
      s.actedBy = 'PZL\\programista';
      if (s.action === VERIFY) {
        const found = verifyProblems(code);
        run.problems = [...run.problems.filter((p) => p.stepNo !== 1), ...found];
        if (found.length > 0) {
          Object.assign(s, { status: 'Błąd', errors: found.length });
          return finish();
        }
      }
      if (APPROVALS.includes(s.action)) {
        s.status = 'Wymaga akcji';
        return finish();
      }
      s.status = 'Zakończony';
      next(no + 1);
    }, 900);
  };
  const finish = () => {
    pg.running = false;
    pg.progress = null;
    run.pin.status = status(run.steps);
    run.pin.errors = run.steps.reduce((t, s) => t + s.errors, 0);
    run.pin.warnings = run.steps.reduce((t, s) => t + s.warnings, 0);
    run.pin.finishedAt = new Date().toISOString();
    emit('Projects.RunFinished', { code });
  };
  setTimeout(() => next(from), 300);
}

const latest = (code: string, pinId: number) => {
  const pg = program(code);
  const run = pg.runs[0];
  if (!run || run.pin.pinId !== pinId) throw new MockError('Refused', 'Akcje są dostępne tylko w najnowszym uruchomieniu przebiegu programu – odśwież ekran.');
  if (pg.running) throw new MockError('Refused', 'Przebieg programu trwa – poczekaj na zakończenie.');
  return run;
};

export const runsMocks: Record<string, MockHandler> = {
  'Projects.GetRun': (params) => {
    const { code, pinId, comparePinId } = params as { code: string; pinId?: number | null; comparePinId?: number | null };
    return view(code, pinId, comparePinId);
  },
  'Projects.StartRun': (params, emit) => {
    const { code } = params as { code: string };
    const pg = program(code);
    if (pg.running) throw new MockError('Refused', 'Przebieg programu już trwa.');
    const no = (pg.runs[0]?.pin.pinNo ?? 0) + 1;
    const run: Run = { pin: pin(no, 'w toku', 0, 0, 0, ''), steps: waiting(1), problems: [] };
    run.pin.startedAt = new Date().toISOString();
    run.pin.startedBy = 'PZL\\programista';
    pg.runs.unshift(run);
    advance(code, run, 1, emit);
    return { started: true, message: 'Przebieg uruchomiony.' };
  },
  'Projects.ContinueRun': (params, emit) => {
    const { code, pinId } = params as { code: string; pinId: number };
    const run = latest(code, pinId);
    const first = run.steps.find((s) => s.status !== 'Zakończony');
    if (!first) throw new MockError('Refused', 'Przebieg nie ma etapu do wykonania.');
    advance(code, run, first.no, emit);
    return { started: true, message: 'Przebieg – dalsze etapy.' };
  },
  'Projects.ConfirmStep': (params, emit) => {
    const { code, pinId, stepNo, comment } = params as { code: string; pinId: number; stepNo: number; comment: string };
    if (!comment?.trim()) throw new MockError('Refused', 'Potwierdzenie wymaga komentarza – napisz, dlaczego akceptujesz.');
    const run = latest(code, pinId);
    const s = run.steps.find((x) => x.no === stepNo);
    if (!s || !['Wymaga akcji', 'Błąd'].includes(s.status)) throw new MockError('Refused', `Etap ${stepNo} nie wymaga potwierdzenia.`);
    if (s.status === 'Błąd' && REJECTS.includes(s.action))
      throw new MockError('Refused', `Błędów etapu „${s.name}” nie można zaakceptować – przebieg odrzucony; popraw i „Wykonaj ponownie”.`);
    const what = s.status === 'Błąd' ? `błędy zaakceptowane (${s.errors})` : 'potwierdzony';
    s.status = 'Zakończony';
    s.comment = `${new Date().toISOString().slice(0, 16).replace('T', ' ')} PZL\\programista – ${what}: ${comment.trim()}`;
    advance(code, run, stepNo + 1, emit);
    return { started: true, message: `Etap ${stepNo} potwierdzony – przebieg idzie dalej.` };
  },
  'Projects.RerunStep': (params, emit) => {
    const { code, pinId, stepNo } = params as { code: string; pinId: number; stepNo: number };
    const run = latest(code, pinId);
    // Atrapa: dane poprawione – błędy znikają, ostrzeżenia zostają.
    for (const s of run.steps.filter((x) => x.no >= stepNo)) Object.assign(s, { status: s.no === stepNo ? 'Do wykonania' : 'Oczekuje', errors: 0, comment: null });
    run.problems = run.problems.filter((p) => p.level !== 'error' || (p.stepNo ?? 0) < stepNo);
    advance(code, run, stepNo, emit);
    return { started: true, message: `Etap ${stepNo} – ponowne wykonanie.` };
  },
};
