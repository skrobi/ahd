// Zakładka Przebieg – stan przebiegu prostym językiem (asystent): nagłówek, wyjaśnienie, co dalej (testy: runBrief.test.ts).
// Statusy etapów i uruchomień – C#: RunStepStatuses, RunStatuses (docs/pipeline-fazy.md, rozdz. 1.2).
import type { RunProblem, RunScreen, RunStep } from '../../../bridge/contracts/runs';
import { plural } from '../../dashboard/dashboard';

export type BriefTone = 'idle' | 'working' | 'ok' | 'attention' | 'error';

/** Co użytkownik może zrobić teraz (główna akcja). */
export type NextAction =
  | { kind: 'start' }
  | { kind: 'continue' }
  | { kind: 'decide'; step: RunStep }
  | { kind: 'wait' }
  | { kind: 'none' };

export type Brief = { tone: BriefTone; headline: string; details: string[]; next: NextAction; done: number; total: number };

/** Co robi etap – prostymi słowami (akcja etapu z definicji przebiegu). */
export const ACTION_TEXT: Record<string, string> = {
  'Weryfikacja programu': 'sprawdzenie, czy program ma wymagane parametry (źródła danych, waluta ACTUALS)',
  'Import źródeł': 'pobranie najnowszych plików (ACTUALS, P1S) – tylko kompletny zestaw, błąd jednego pliku wycofuje wszystkie',
  'Przypięcie stanu': 'zapamiętanie stanu danych, na którym liczy się przebieg',
  Kontrole: 'sprawdzenie danych regułami walidacji',
  Zatwierdzenie: 'zatwierdzenie przez analityka',
  'Zatwierdzenie ACTUALS': 'zatwierdzenie kosztów ACTUALS – trafią do struktury programu',
  'Uruchomienie ETC': 'powiadomienie CAM-ów i czekanie na ich estymacje ETC',
  'Zatwierdzenie ETC': 'zatwierdzenie estymacji ETC od CAM-ów',
  'Łączenie źródeł': 'przypisanie kosztów do pakietów pracy (WP) i CAM-ów',
  'Zamknięcie okresu': 'zamknięcie okresu – po zatwierdzeniu przebieg tylko do odczytu',
};

/** Etykieta przycisku potwierdzenia (jak RunStepView.ConfirmText w C#). */
export function confirmLabel(step: RunStep): string {
  if (step.status === 'Błąd') return 'Akceptuję błędy – idź dalej';
  switch (step.action) {
    case 'Zatwierdzenie ACTUALS':
      return 'Zatwierdzam koszty ACTUALS';
    case 'Zatwierdzenie ETC':
      return 'Akceptuję estymacje';
    case 'Uruchomienie ETC':
      return 'Kontynuuj bez brakujących estymacji';
    case 'Zamknięcie okresu':
      return 'Zamykam okres';
    case 'Łączenie źródeł':
      return 'Kontynuuj bez tych elementów';
    default:
      return 'Potwierdzam – idź dalej';
  }
}

/** Stan etapu dla człowieka. */
export function stepState(step: RunStep): { tone: BriefTone; label: string } {
  switch (step.status) {
    case 'Zakończony':
      return step.errors > 0
        ? { tone: 'attention', label: `zrobione – zaakceptowano ${plural(step.errors, 'błąd', 'błędy', 'błędów')}` }
        : step.warnings > 0
          ? { tone: 'ok', label: `zrobione – ${plural(step.warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')}` }
          : { tone: 'ok', label: 'zrobione' };
    case 'W toku':
      return { tone: 'working', label: 'w toku…' };
    case 'Błąd':
      return { tone: 'error', label: `zatrzymany – ${plural(step.errors, 'błąd', 'błędy', 'błędów')}` };
    case 'Wymaga akcji':
      return { tone: 'attention', label: 'czeka na Twoją decyzję' };
    case 'Nieaktualny':
      return { tone: 'idle', label: 'do powtórzenia (zmieniły się dane wcześniejszego etapu)' };
    case 'Do wykonania':
      return { tone: 'idle', label: 'gotowy do wykonania' };
    default:
      return { tone: 'idle', label: 'jeszcze nie' };
  }
}

const quote = (s: RunStep) => `etap ${s.no} „${s.name}”`;

/** Stan przebiegu jako krótka wiadomość asystenta. */
export function brief(view: RunScreen): Brief {
  const steps = view.steps;
  const total = steps.length;
  const done = steps.filter((s) => s.status === 'Zakończony').length;
  const pin = view.pin;
  const base = { done, total };
  if (!view.available) return { ...base, tone: 'idle', headline: 'Moduł Przebiegi nie jest uruchomiony.', details: ['Przebiegu nie da się teraz pokazać ani uruchomić.'], next: { kind: 'none' } };
  if (!pin) return { ...base, tone: 'idle', headline: 'Ten program nie ma jeszcze przebiegu.', details: ['Uruchom pierwszy przebieg – pobiorę dane, sprawdzę je i powiem, czy coś wymaga Twojej uwagi.'], next: view.canStart ? { kind: 'start' } : { kind: 'none' } };

  const name = `${pin.code} #${pin.pinNo}`;
  const current = steps.find((s) => s.status === 'W toku');
  if (view.running || current) {
    const at = current ?? steps.find((s) => s.status !== 'Zakończony');
    return {
      ...base,
      tone: 'working',
      headline: `Pracuję nad przebiegiem ${name}.`,
      details: [
        at ? `Teraz: ${quote(at)} – ${ACTION_TEXT[at.action] ?? at.name.toLowerCase()}. Zrobione ${done} z ${total} etapów.` : `Zrobione ${done} z ${total} etapów.`,
        ...(view.progress ? [view.progress] : []),
        'Nie musisz czekać na tym ekranie – dam znać powiadomieniem, gdy skończę albo będę potrzebował decyzji.',
      ],
      next: { kind: 'wait' },
    };
  }

  const older = !pin.isLatest ? ['To starsze uruchomienie – tylko do podglądu. Decyzje podejmuje się w najnowszym.'] : [];
  if (pin.isFrozen) older.push(pin.frozenText || 'Okres zamknięty – przebieg tylko do odczytu.');
  const failed = steps.find((s) => s.status === 'Błąd');
  if (failed) {
    return {
      ...base,
      tone: 'error',
      headline: `Zatrzymałem się na etapie ${failed.no} „${failed.name}” – ${plural(failed.errors, 'błąd blokuje', 'błędy blokują', 'błędów blokuje')} dalszą pracę.`,
      details: [
        `Zrobione ${done} z ${total} etapów. Błędy opisuję niżej, w „Co znalazłem”.`,
        // Błędów Weryfikacji programu i Importu źródeł nie można zaakceptować (C#: RunActions.Rejects → canConfirm false).
        failed.canConfirm
          ? 'Masz dwie drogi: popraw dane (np. strukturę albo słownik) i kliknij „Sprawdź ponownie”, albo – jeśli błąd jest znany i wynik mimo to jest dobry – zaakceptuj go z komentarzem.'
          : failed.action === 'Weryfikacja programu'
            ? 'Program nie ma wymaganych parametrów – kliknij „Uzupełnij parametry…” (albo popraw je w zakładce Konfiguracja i „Sprawdź ponownie”). Tych błędów nie można zaakceptować.'
            : 'Popraw przyczynę (np. pliki źródeł) i kliknij „Sprawdź ponownie” – tych błędów nie można zaakceptować, przebieg jest odrzucony.',
        ...older,
      ],
      next: failed.canConfirm || failed.canRerun ? { kind: 'decide', step: failed } : { kind: 'none' },
    };
  }
  const waiting = steps.find((s) => s.status === 'Wymaga akcji');
  if (waiting) {
    const warnings = waiting.warnings > 0 ? [`Do przejrzenia: ${plural(waiting.warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')} (niżej, w „Co znalazłem”) – ${waiting.warnings === 1 ? 'nie blokuje, ale potrzebuje' : 'nie blokują, ale potrzebują'} Twojej świadomej zgody.`] : [];
    return {
      ...base,
      tone: 'attention',
      headline: `Czekam na Twoją decyzję: ${quote(waiting)}.`,
      details: [`Ten etap to ${ACTION_TEXT[waiting.action] ?? waiting.name.toLowerCase()}. Zrobione ${done} z ${total} etapów.`, ...warnings, ...older],
      next: waiting.canConfirm ? { kind: 'decide', step: waiting } : { kind: 'none' },
    };
  }
  if (done < total) {
    const next = steps.find((s) => s.status !== 'Zakończony')!;
    return {
      ...base,
      tone: 'attention',
      headline: `Przebieg ${name} czeka na dalsze etapy.`,
      details: [`Następny: ${quote(next)} – ${stepState(next).label}. Zrobione ${done} z ${total} etapów.`, ...older],
      next: view.canContinue ? { kind: 'continue' } : { kind: 'none' },
    };
  }
  if (total === 0) {
    return { ...base, tone: 'error', headline: `Przebieg ${name} został przerwany.`, details: [pin.summary || pin.status, 'Uruchom nowy przebieg – zacznę od początku.', ...older], next: view.canStart && pin.isLatest ? { kind: 'start' } : { kind: 'none' } };
  }
  const accepted = steps.reduce((t, s) => t + s.errors, 0);
  const warnings = steps.reduce((t, s) => t + s.warnings, 0);
  const tail = accepted > 0 ? `Błędy zaakceptowane przez analityka: ${accepted} (z komentarzem przy etapie).` : warnings > 0 ? `Do przejrzenia: ${plural(warnings, 'ostrzeżenie', 'ostrzeżenia', 'ostrzeżeń')} – ${warnings === 1 ? 'nie blokuje' : 'nie blokują'} wyniku.` : 'Bez błędów i ostrzeżeń.';
  return {
    ...base,
    tone: accepted > 0 || warnings > 0 ? 'attention' : 'ok',
    headline: accepted > 0 || warnings > 0 ? `Przebieg ${name} zakończony.` : `Przebieg ${name} zakończony – wszystko w porządku.`,
    details: [`Wykonane wszystkie etapy (${total}). ${tail}`, ...older],
    next: { kind: 'none' },
  };
}

/** Problemy pogrupowane po kontroli (najpierw błędy): kontrola, poziom, wpisy. */
export function groupProblems(problems: RunProblem[]): Array<{ check: string; level: 'error' | 'warning'; stepNo: number | null; items: RunProblem[] }> {
  const groups = new Map<string, { check: string; level: 'error' | 'warning'; stepNo: number | null; items: RunProblem[] }>();
  for (const p of problems) {
    const key = `${p.level}|${p.check}`;
    const g = groups.get(key) ?? { check: p.check, level: p.level, stepNo: p.stepNo, items: [] };
    g.items.push(p);
    groups.set(key, g);
  }
  return [...groups.values()].sort((a, b) => (a.level === b.level ? 0 : a.level === 'error' ? -1 : 1));
}

/** Zdanie asystenta o porównaniu z wcześniejszym uruchomieniem (null – bez porównania). */
export function compareLine(view: RunScreen): string | null {
  const c = view.comparison;
  if (!c) return null;
  const name = `${c.base.code} #${c.base.pinNo}${c.base.isPeriodClose ? ` (zamknięcie ${c.base.period})` : ''}`;
  const still = c.same + c.changed;
  const parts = [
    c.new > 0 && plural(c.new, 'nowy problem', 'nowe problemy', 'nowych problemów'),
    c.resolvedCount > 0 && plural(c.resolvedCount, 'rozwiązany', 'rozwiązane', 'rozwiązanych'),
    still > 0 && `${still} nadal${c.changed > 0 ? ` (w tym ${c.changed} ze zmienioną kwotą)` : ''}`,
  ].filter(Boolean);
  return `W porównaniu z ${name}: ${parts.length ? parts.join(', ') : 'bez zmian – te same wyniki kontroli'}.`;
}
