import { describe, expect, it } from 'vitest';
import type { RunPin, RunScreen, RunStep } from '../../../bridge/contracts/runs';
import { brief, compareLine, confirmLabel, groupProblems, stepState } from './runBrief';

const pin = (extra: Partial<RunPin> = {}): RunPin => ({
  pinId: 1, code: '2026-T48', pinNo: 4, status: 'zakończony', startedAt: '', startedBy: 'u', finishedAt: null, errors: 0, warnings: 0, summary: null,
  period: null, isClosingWeek: false, isFrozen: false, frozenText: '', isLatest: true, ...extra,
});
const step = (no: number, status: string, extra: Partial<RunStep> = {}): RunStep => ({
  no, name: `Etap ${no}`, action: 'Kontrole', status, startedAt: null, finishedAt: null, actedBy: null, errors: 0, warnings: 0, comment: null, canConfirm: false, canRerun: false, ...extra,
});
const screen = (steps: RunStep[], extra: Partial<RunScreen> = {}): RunScreen => ({
  code: 'M28', available: true, running: false, progress: null, pins: [pin()], pin: pin(), steps, problems: [], canStart: true, canContinue: false, problemTotal: 0, compareOptions: [], comparison: null, ...extra,
});

describe('przebieg – komunikat asystenta', () => {
  it('bez przebiegu – start', () => {
    const b = brief(screen([], { pin: null, pins: [] }));
    expect(b.headline).toMatch(/nie ma jeszcze przebiegu/);
    expect(b.next.kind).toBe('start');
  });

  it('w toku – co teraz i ile zrobione', () => {
    const b = brief(screen([step(1, 'Zakończony'), step(2, 'W toku', { action: 'Łączenie źródeł' }), step(3, 'Oczekuje')], { running: true, progress: 'reguła 3 z 9' }));
    expect(b.tone).toBe('working');
    expect(b.details[0]).toBe('Teraz: etap 2 „Etap 2” – przypisanie kosztów do pakietów pracy (WP) i CAM-ów. Zrobione 1 z 3 etapów.');
    expect(b.details).toContain('reguła 3 z 9');
    expect(b.next.kind).toBe('wait');
  });

  it('błąd – zatrzymany, decyzja na etapie z błędem', () => {
    const failed = step(2, 'Błąd', { errors: 3, canConfirm: true, canRerun: true });
    const b = brief(screen([step(1, 'Zakończony'), failed, step(3, 'Oczekuje')]));
    expect(b.tone).toBe('error');
    expect(b.headline).toBe('Zatrzymałem się na etapie 2 „Etap 2” – 3 błędy blokują dalszą pracę.');
    expect(b.next).toEqual({ kind: 'decide', step: failed });
    expect(confirmLabel(failed)).toBe('Akceptuję błędy – idź dalej');
    expect(b.details.some((d) => d.includes('zaakceptuj go z komentarzem'))).toBe(true);
  });

  it('błąd etapu bez akceptacji (Weryfikacja programu, Import źródeł) – bez propozycji akceptacji', () => {
    const verify = step(1, 'Błąd', { action: 'Weryfikacja programu', errors: 2, canRerun: true });
    const v = brief(screen([verify, step(2, 'Oczekuje')]));
    expect(v.next).toEqual({ kind: 'decide', step: verify });
    expect(v.details.some((d) => d.includes('Uzupełnij parametry') && d.includes('nie można zaakceptować'))).toBe(true);
    expect(v.details.some((d) => d.includes('zaakceptuj go'))).toBe(false);
    const imp = step(2, 'Błąd', { action: 'Import źródeł', errors: 1, canRerun: true });
    const i = brief(screen([step(1, 'Zakończony'), imp]));
    expect(i.details.some((d) => d.includes('przebieg jest odrzucony'))).toBe(true);
  });

  it('wymaga akcji – decyzja z ostrzeżeniami; starsze uruchomienie bez akcji', () => {
    const wait = step(3, 'Wymaga akcji', { action: 'Zatwierdzenie ETC', warnings: 2, canConfirm: true });
    const b = brief(screen([step(1, 'Zakończony'), step(2, 'Zakończony'), wait]));
    expect(b.headline).toBe('Czekam na Twoją decyzję: etap 3 „Etap 3”.');
    expect(b.details.join(' ')).toMatch(/2 ostrzeżenia/);
    expect(confirmLabel(wait)).toBe('Akceptuję estymacje');
    const old = brief(screen([step(1, 'Wymaga akcji')], { pin: pin({ isLatest: false }) }));
    expect(old.next.kind).toBe('none');
    expect(old.details.join(' ')).toMatch(/starsze uruchomienie/);
  });

  it('zakończony – bez problemów albo z ostrzeżeniami', () => {
    expect(brief(screen([step(1, 'Zakończony'), step(2, 'Zakończony')])).headline).toBe('Przebieg 2026-T48 #4 zakończony – wszystko w porządku.');
    const w = brief(screen([step(1, 'Zakończony', { warnings: 1 })]));
    expect(w.tone).toBe('attention');
    expect(w.details[0]).toBe('Wykonane wszystkie etapy (1). Do przejrzenia: 1 ostrzeżenie – nie blokuje wyniku.');
    expect(stepState(step(1, 'Zakończony', { errors: 2 })).label).toBe('zrobione – zaakceptowano 2 błędy');
  });

  it('problemy pogrupowane po kontroli, najpierw błędy', () => {
    const p = (check: string, level: 'error' | 'warning') => ({ stepNo: 1, check, level, element: null, message: '', amount: null });
    expect(groupProblems([p('A', 'warning'), p('B', 'error'), p('A', 'warning')]).map((g) => `${g.check}:${g.items.length}`)).toEqual(['B:1', 'A:2']);
  });
});

describe('przebieg – porównanie', () => {
  const cmp = (extra = {}) => ({ base: pin({ pinNo: 3 }), checks: [], resolved: [], new: 0, same: 0, changed: 0, resolvedCount: 0, ...extra });
  it('bez porównania – brak zdania', () => {
    expect(compareLine(screen([]))).toBeNull();
  });
  it('nowe, rozwiązane, bez zmian', () => {
    expect(compareLine(screen([], { comparison: cmp({ new: 2, resolvedCount: 1, same: 3, changed: 1 }) }))).toBe(
      'W porównaniu z 2026-T48 #3: 2 nowe problemy, 1 rozwiązany, 4 nadal (w tym 1 ze zmienioną kwotą).',
    );
  });
  it('bez zmian', () => {
    expect(compareLine(screen([], { comparison: cmp() }))).toBe('W porównaniu z 2026-T48 #3: bez zmian – te same wyniki kontroli.');
  });
});
