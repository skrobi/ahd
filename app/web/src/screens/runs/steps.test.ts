import { describe, expect, it } from 'vitest';
import type { RunActionNames, RunStepView } from '../../bridge/contracts/runTemplates';
import { canMove, gateText, insertStep, nextName, rulesWord, stepInput, summary } from './steps';

const a: RunActionNames = {
  import: 'Import źródeł', pin: 'Przypięcie stanu', checks: 'Kontrole', approval: 'Zatwierdzenie', approveActuals: 'Zatwierdzenie ACTUALS',
  approveEtc: 'Zatwierdzenie ETC', reconcile: 'Łączenie źródeł', closePeriod: 'Zamknięcie okresu', startEtc: 'Uruchomienie ETC',
};
const step = (action: string, extra: Partial<RunStepView> = {}): RunStepView => ({
  name: action, action, warningGate: 'Potwierdzenie', approval: false, description: '', condition: 'Każdy przebieg', notify: false, rules: [], fixed: false, ...extra,
});

describe('kafelki szablonu przebiegu', () => {
  it('bramka i zawartość jak na ekranie WPF', () => {
    expect(gateText(step('Kontrole'), a)).toBe('WARNING: potwierdzenie');
    expect(gateText(step('Kontrole', { approval: true }), a)).toBe('czeka na zatwierdzenie');
    expect(gateText(step('Zatwierdzenie ETC', { condition: 'Przebieg zamykający' }), a)).toBe('czeka na zatwierdzenie · przebieg zamykający');
    expect(gateText(step('Zamknięcie okresu'), a)).toBe('czeka na zatwierdzenie · przebieg zamykający');
    expect(gateText(step('Import źródeł', { fixed: true }), a)).toBe('stały – konfiguracja programu');
    expect(summary(step('Kontrole'), a)).toBe('brak reguł – zaznacz');
    expect(summary(step('Kontrole', { rules: ['A', 'B', 'C', 'D'] }), a)).toBe('4 reguły: A, B, C…');
    expect(summary(step('Zatwierdzenie ETC', { notify: true }), a)).toBe('klocek systemowy – Finanse zatwierdzają ETC CAM-ów; cykl tygodniowy; powiadomienie CAM-ów');
    expect([1, 2, 5, 12, 22, 25].map(rulesWord)).toEqual(['reguła', 'reguły', 'reguł', 'reguł', 'reguły', 'reguł']);
  });

  it('nowy etap przed zamknięciem okresu, przesuwanie bez etapów stałych, nazwy', () => {
    const steps = [step('Import źródeł', { fixed: true }), step('Kontrole'), step('Zamknięcie okresu')];
    expect(insertStep(steps, step('Zatwierdzenie'), a).index).toBe(2);
    expect(insertStep(steps.slice(0, 2), step('Zamknięcie okresu'), a).index).toBe(2);
    expect(canMove(steps, 1, -1)).toBe(false);
    expect(canMove(steps, 1, 1)).toBe(true);
    expect(nextName('Walidacja', ['walidacja', 'Walidacja 2'])).toBe('Walidacja 3');
  });
});

describe('zapis etapu', () => {
  it('bez pola „fixed” – C# RunStepInput odrzuca nieznane pola', () => {
    const input = stepInput(step('Import źródeł', { fixed: true, rules: ['R1'] }));
    expect(Object.keys(input).sort()).toEqual(['action', 'approval', 'condition', 'description', 'name', 'notify', 'rules', 'warningGate']);
    expect(input.rules).toEqual(['R1']);
  });
});

describe('Uruchomienie ETC', () => {
  it('kafelek: czeka na estymacje CAM-ów, cykl z warunku', () => {
    const s = step('Uruchomienie ETC', { condition: 'Każdy przebieg', notify: true });
    expect(gateText(s, a)).toBe('czeka na estymacje CAM-ów (brakujące – potwierdzenie) · każdy przebieg');
    expect(summary(s, a)).toBe('klocek systemowy – powiadomienie CAM-ów, czeka na ich estymacje; cykl tygodniowy');
  });
});
