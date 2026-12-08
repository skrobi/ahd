import type { KpiGroup, ProjectListEntry, ProjectOverview, ProjectRun } from '../contracts/projects';
import { MockError, type MockHandler } from './mockTransport';

// Programy testowe – kody i typy jak w PZL; czasy przebiegów liczone od „teraz”.
const hoursAgo = (h: number) => new Date(Date.now() - h * 3_600_000).toISOString();
const folder = (code: string) => `\\\\serwer\\udzial\\PZL-EV-TEST\\Projekty\\${code}`;
const run = (no: number, status: string, h: number, errors: number, warnings: number, summary: string | null): ProjectRun => ({
  label: `2026-T48 #${no} – ${status}`,
  status,
  startedAt: hoursAgo(h + 0.2),
  finishedAt: status === 'w toku' ? null : hoursAgo(h),
  errors,
  warnings,
  summary,
  running: status === 'w toku',
});

let projects: ProjectListEntry[] = [
  { code: 'M28', name: 'M28 Skytruck – modernizacja awioniki', type: 'CAS', typeLabel: 'CAS Compliance', folder: folder('M28'), lastRun: run(4, 'zakończony z błędami', 20, 3, 5, 'P2 Walidacja: 3 reguły ERROR (koszty bez WP, brak kursu CAS, data spoza okresu), 5 ostrzeżeń') },
  { code: 'S70', name: 'S-70i Black Hawk – kabiny', type: 'SAC', typeLabel: 'SAC (Sikorsky)', folder: folder('S70'), lastRun: run(2, 'w toku', 0.1, 0, 0, null) },
  { code: 'S70-ENG', name: 'S-70i – inżynieria seryjna', type: 'SAC', typeLabel: 'SAC (Sikorsky)', folder: folder('S70-ENG'), lastRun: run(7, 'zakończony z ostrzeżeniami', 30, 0, 2, 'Zmiana po przypięciu – 2 nowe pliki ACTUALS') },
  { code: 'BH-KITS', name: 'Black Hawk – zestawy modyfikacyjne', type: 'SAC', typeLabel: 'SAC (Sikorsky)', folder: folder('BH-KITS'), lastRun: run(3, 'wymaga akcji', 5, 0, 1, 'Zatwierdzenie ETC czeka na Finanse') },
  { code: 'W3A', name: 'W-3A Sokół – przegląd i naprawa', type: 'WEWNETRZNY', typeLabel: 'Wewnętrzny', folder: folder('W3A'), lastRun: run(12, 'zakończony', 52, 0, 0, 'Bez problemów') },
  { code: 'MRO-2026', name: 'Obsługa techniczna floty 2026', type: 'WEWNETRZNY', typeLabel: 'Wewnętrzny', folder: folder('MRO-2026'), lastRun: run(1, 'zatrzymany – błąd', 3, 2, 0, 'Przebieg odrzucony – program nie ma 2 wymaganych parametrów') },
  { code: 'CAS-TOOL', name: 'Oprzyrządowanie CAS – linia 3', type: 'CAS', typeLabel: 'CAS Compliance', folder: folder('CAS-TOOL'), lastRun: run(1, 'przerwany błędem', 100, 1, 0, 'Brak połączenia z PZLPROD') },
  { code: 'R44-PL', name: 'Program szkoleniowy – śmigłowce lekkie', type: 'WEWNETRZNY', typeLabel: 'Wewnętrzny', folder: folder('R44-PL'), lastRun: null },
];

export const projectsMocks: Record<string, MockHandler> = {
  'Projects.GetList': () => projects,
  'Projects.Delete': (params) => {
    const { code } = params as { code: string };
    const project = projects.find((p) => p.code === code);
    if (!project) throw new MockError('Refused', `Nie ma programu ${code}.`);
    if (project.lastRun?.running) throw new MockError('Refused', `Przebieg programu ${code} trwa – usuń program po jego zakończeniu.`);
    projects = projects.filter((p) => p.code !== code);
    return true;
  },
  'Projects.GetOverview': (params): ProjectOverview => {
    const { code } = params as { code: string };
    const p = projects.find((x) => x.code === code);
    if (!p) throw new MockError('NotFound', `Nie ma programu ${code}.`);
    const cas = p.type === 'CAS';
    const approved = p.lastRun !== null && p.lastRun.errors === 0;
    const kpis: KpiGroup[] = [
      { name: 'Operational EV', tiles: [{ label: 'BAC HOURS', value: '184 520,00', hint: 'budżet godzin – Harmonogram i budżet', pending: false }] },
      { name: 'Materials', tiles: [{ label: 'BAC MATERIAL', value: '12 480 300,00', hint: 'budżet materiałów', pending: false }] },
      {
        name: 'Financial EV',
        tiles: [
          { label: 'BAC', value: '48 920 000,00', hint: 'budżet kosztowy – Harmonogram i budżet', pending: false },
          { label: 'ACWP', value: '21 384 117,52', hint: cas ? 'koszt po narzutach CAS (TOTAL COST), PLN; dane zatwierdzone w przebiegu 2026-T47 #3' : `koszt rzeczywisty narastająco – Value in Obj. Crcy, PLN; ${approved ? 'dane zatwierdzone w przebiegu 2026-T47 #3' : 'ostatni import ACTUALS (niezatwierdzone)'}, bez wykluczeń`, pending: false },
          { label: 'Koszt bez WP', value: '184 220,10', hint: 'bez przypisania do WP: 160 004,10 (brak WP / kilka WP – O45); elementy CES spoza nakładki: 24 216,00', pending: false },
          ...['BCWS', 'BCWP', 'CPI', 'SPI', 'EAC'].map((k) => ({ label: k, value: '—', hint: 'po obliczeniu EV w przebiegu', pending: true })),
        ],
      },
    ];
    return {
      code: p.code,
      name: p.name,
      type: p.type,
      typeLabel: p.typeLabel,
      createdAt: '2026-09-14T09:12:00+02:00',
      createdBy: 'PZL\\anowak',
      lastRun: p.lastRun,
      stage: p.lastRun ? (p.lastRun.running ? 'Etap 3 z 8 „Walidacja ACTUALS” – w toku. Zrobione 2 z 8.' : 'Wszystkie etapy zakończone (8 z 8).') : null,
      indicators: !p.lastRun || p.code === 'MRO-2026' || p.code === 'CAS-TOOL' ? null : {
      pinId: 10,
      runLabel: '2026-T47 #3',
      runStatus: 'zakończony',
      dataAt: '2026-12-02T16:20:00+01:00',
      savedAt: '2026-12-02T16:21:00+01:00',
      savedBy: 'PZL\\anowak',
      note: p.lastRun.running ? `Przebieg ${p.lastRun.label} jeszcze się nie zakończył – wskaźniki z ostatniego zakończonego przebiegu 2026-T47 #3.` : null,
      statuses: [
        approved
          ? { key: 'structure', text: 'ACTUALS struktury: zatwierdzone w przebiegu 2026-T47 #3 (stan z 24.11.2026 07:40)', details: 'Koszty struktury w stanie danych z chwili przypięcia przebiegu 2026-T47 #3 – nowszy import RABIT ich nie zmienia (docs/pipeline-fazy.md, rozdz. 4.1).', tone: 'neutral' }
          : { key: 'structure', text: 'ACTUALS struktury: ostatni import – niezatwierdzone', details: 'Brak przebiegu z zatwierdzonymi danymi ACTUALS – struktura pokazuje koszty z ostatniego importu RABIT.', tone: 'warning' },
        { key: 'rabit', text: 'Dane RABIT z 2026-12-02 06:00 · import 2026-12-02 14:15 · sprawdzone 2026-12-02 14:15', details: 'Koszty (ACWP) – najnowsza zaimportowana wersja każdego pliku ACTUALS:\n• ACTUALS_M28_2026-11.xlsx: raport RABIT 2026-12-02 06:00, import 2026-12-02 14:15\n• ACTUALS_S70_2026-11.xlsx: raport RABIT 2026-12-02 06:00, import 2026-12-02 14:15', tone: 'neutral' },
        p.code === 'CAS-TOOL'
          ? { key: 'production', text: 'Produkcja: brak danych', details: 'Brak połączenia z PZLPROD (splmcd03) – kolumny produkcyjne puste.', tone: 'warning' }
          : { key: 'production', text: 'Produkcja (PZLPROD) 2026-12-02 16:20', details: 'Operational EV i Actual Material odczytane na żywo z PZLPROD (LOG.vAHDD, LOG.vAPD) – elementów z danymi: 1 284.', tone: 'neutral' },
        { key: 'currency', text: cas ? 'Waluta: PLN (Object currency / Value in Obj. Crcy)' : 'Waluta: USD (Transaction currency / Value in Trans. Crcy)', details: 'Zestaw walutowy ACTUALS (Konfiguracja → „Parametry programu”).', tone: 'neutral' },
      ],
      kpis,
      structure: { wps: 214, cams: 31, elementsWithoutWp: p.code === 'M28' ? 6 : 0, wpsWithoutBudget: p.code === 'M28' ? 4 : 0, start: '2025-03-01', finish: '2028-06-30' },
      },
      hasBurdenReport: cas,
      folders: {
        path: p.folder,
        preview: `${p.folder}\n├── Finanse\\<RRRR-MM>\n├── CAM\\<RRRR-MM>\\Wyslane\n├── CAM\\<RRRR-MM>\\Zwrocone\n└── EV\\<RRRR-MM>`,
        checkLevel: p.code === 'R44-PL' ? 'warning' : 'ok',
        checkMessage: p.code === 'R44-PL' ? 'Brak folderów: CAM, EV' : 'Struktura folderów zgodna z konfiguracją',
        itRequest: `Proszę o nadanie osobom pełniącym funkcję CAM w programie ${p.code} prawa zapisu do folderów ${p.folder}\\CAM\\<RRRR-MM>\\Zwrocone (pliki zwracane przez CAM) oraz prawa odczytu do ${p.folder}\\CAM\\<RRRR-MM>\\Wyslane. Lista CAM – słownik „WP i CAM” programu w PZL-EV.`,
      },
      readAt: new Date().toISOString(),
    };
  },
  'Projects.ExportReport': (params) => {
    const { code, report } = params as { code: string; report: string };
    const file = report === 'casCosts' ? `${code}_koszty_CES.xlsx` : `${code}_koszty.xlsx`;
    return { done: true, message: `Zapisano – 4 812 wierszy (Project definition × Cost Element)${report === 'casCosts' ? '; uwagi: 3 (arkusz „Uwagi”).' : '.'}`, path: `C:\\Users\\programista\\Documents\\${file}` };
  },
  'Projects.CreateFolders': () => ({ done: true, message: 'Utworzono foldery: CAM, EV.', path: null }),
};
