import type { DashboardEvent, DashboardOverview, DashboardProblem } from '../contracts/dashboard';
import { MockError, type MockHandler } from './mockTransport';

// Dane testowe Pulpitu – czasy liczone od „teraz”, żeby grupowanie po dniach (Dzisiaj, Wczoraj…) było widoczne.
const hoursAgo = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();

let problems: DashboardProblem[] = [
  { problemId: 412, level: 'error', source: 'Import #87', text: 'ACTUALS_M28_2026-11.xlsx: brak kolumny „Value in Obj. Crcy” – plik nie został załadowany', at: hoursAgo(2) },
  { problemId: 411, level: 'error', source: 'Import #87', text: 'CES_COSTS_S70.csv: 14 wierszy z datą księgowania spoza okresu 2026-11', at: hoursAgo(2.2) },
  { problemId: 405, level: 'error', source: 'Przebieg', text: 'M28 · 2026-T48: etap P2 Walidacja zakończony błędem – 3 reguły ERROR', at: hoursAgo(20) },
  { problemId: 410, level: 'warning', source: 'Import #87', text: 'RABIT_export_0112.xlsx: plik nierozpoznany – żadna definicja źródła nie pasuje do kolumn', at: hoursAgo(2.1) },
  { problemId: 404, level: 'warning', source: 'Słowniki', text: 'Kursy walut: brak kursu USD/PLN CAS na 2026-12', at: hoursAgo(26) },
  { problemId: 401, level: 'warning', source: 'Przebieg', text: 'S70 · 2026-T48: zmiana po przypięciu – 2 nowe pliki ACTUALS po znaczniku stanu', at: hoursAgo(30) },
  { problemId: 398, level: 'warning', source: 'Mapowanie', text: 'M28: 6 elementów SAP bez przypisania do struktury P1S (Legacy WBS)', at: hoursAgo(52) },
  { problemId: 395, level: 'warning', source: 'CAM', text: 'BH-WP-114: estymacja ETC po terminie cyklu 2026-T48', at: hoursAgo(70) },
];

const users = ['PZL\\anowak', 'PZL\\jkowalski', 'PZL\\pwisniewska', 'PZL\\mzielinski', 'PZL\\kduda'];
const templates: Array<[string, string]> = [
  ['Import', 'Import #{n} zakończony: 12 zaimportowane, 1 nierozpoznany'],
  ['M28 · 2026-T48', 'Etap P1 Przypięcie stanu potwierdzony z komentarzem „dane z 30.11”'],
  ['Słowniki', 'Kursy walut: dodano 3 wiersze (USD, EUR) z Excela'],
  ['S70 · 2026-T48', 'Nowy przebieg uruchomiony (szablon „CAS”)'],
  ['Pulpit', 'Problem #{p} (Import) oznaczony jako rozwiązany'],
  ['Administracja', 'Lokalizacja RABIT „Koszty CES” zmieniona: folder /RABIT/CES/2026'],
  ['CAM', 'Estymacja BH-WP-{p} wysłana do zatwierdzenia'],
  ['M28 · 2026-T48', 'Etap P2 Walidacja: 3 błędy, 5 ostrzeżeń'],
  ['Programy', 'Struktura M28: wczytano WP, CAM i budżet z Excela (214 wierszy)'],
];
const events: DashboardEvent[] = Array.from({ length: 60 }, (_, i) => {
  const [where, message] = templates[i % templates.length]!;
  return {
    at: hoursAgo(1 + i * 2.3 + (i % 3) * 0.4),
    where,
    who: users[(i * 3) % users.length]!,
    message: message.replace('{n}', String(87 - Math.floor(i / 9))).replace('{p}', String(390 - i)),
  };
});

export const dashboardMocks: Record<string, MockHandler> = {
  'Dashboard.GetOverview': (): DashboardOverview => {
    const week = Math.ceil((Date.now() - Date.UTC(new Date().getFullYear(), 0, 1)) / 604_800_000);
    const day = new Date().toLocaleDateString('pl-PL', { weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' });
    return {
      eyebrow: `Tydzień ${week} · ${day.replace(',', '')} · okres ${new Date().toISOString().slice(0, 7)}`,
      readAt: new Date().toISOString(),
      cards: [
        {
          code: 'Import RABIT', tag: 'G1', subtitle: `Ostatni import #87 · ${new Date(hoursAgo(2)).toLocaleString('pl-PL', { dateStyle: 'short', timeStyle: 'short' })} · PZL\\anowak`,
          moduleKey: 'import', tone: 'error',
          pills: [{ tone: 'error', text: 'zakończony z błędami' }, { tone: 'ok', text: '12 zaimportowane' }, { tone: 'warning', text: '1 nierozpoznane' }, { tone: 'error', text: '2 z błędem' }],
        },
        {
          code: 'Źródła importu', tag: 'Administracja', subtitle: 'Definicje źródeł i lokalizacje RABIT', moduleKey: 'administration', tone: 'ok',
          pills: [{ tone: 'ok', text: 'definicje aktywne: 7 z 8' }, { tone: 'ok', text: 'lokalizacje aktywne: 4 z 4' }],
        },
        {
          code: 'Słowniki globalne', tag: 'MS SQL', subtitle: 'Bieżące wiersze – pzltestdb / PZLTEST, tabele FINOP.PZLEV_*', moduleKey: 'master-data', tone: 'ok',
          pills: [{ tone: 'ok', text: 'kalendarz: 104' }, { tone: 'ok', text: 'stawki: 38' }, { tone: 'ok', text: 'kursy: 26' }, { tone: 'ok', text: 'Cost Category: 17' }, { tone: 'ok', text: 'osoby: 61' }],
        },
      ],
      attention: problems,
      events,
    };
  },
  'Dashboard.ResolveProblem': (params) => {
    const { problemId } = params as { problemId: number };
    if (problemId <= 0) throw new MockError('InvalidParams', 'Niepoprawny numer problemu');
    const problem = problems.find((p) => p.problemId === problemId);
    problems = problems.filter((p) => p.problemId !== problemId);
    if (problem) events.unshift({ at: new Date().toISOString(), where: 'Pulpit', who: 'PZL\\programista', message: `Problem #${problemId} (${problem.source}) oznaczony jako rozwiązany: ${problem.text}` });
    return true;
  },
};
