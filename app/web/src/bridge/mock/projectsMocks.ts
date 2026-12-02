import type { ProjectListEntry, ProjectRun } from '../contracts/projects';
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
  { code: 'MRO-2026', name: 'Obsługa techniczna floty 2026', type: 'WEWNETRZNY', typeLabel: 'Wewnętrzny', folder: folder('MRO-2026'), lastRun: run(9, 'zakończony', 76, 0, 0, null) },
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
  'Projects.Open': () => true,
  'Projects.New': () => true,
};
