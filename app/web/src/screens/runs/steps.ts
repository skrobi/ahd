import type { RunActionNames, RunStepInput, RunStepView } from '../../bridge/contracts/runTemplates';

// Kafelek etapu szablonu (dotąd RunStepTileViewModel WPF): rodzaj etapu, bramka i zawartość kafelka. Zapis normalizuje C#
// (RunTemplatesApi.Step).

export const CLOSING = 'Przebieg zamykający';

export function kind(step: RunStepView, a: RunActionNames) {
  const action = step.action;
  return {
    fixed: step.fixed,
    checks: action === a.checks,
    approvalAction: action === a.approval || action === a.approveActuals || action === a.approveEtc || action === a.closePeriod,
    actuals: action === a.approveActuals,
    etc: action === a.approveEtc,
    startEtc: action === a.startEtc,
    reconcile: action === a.reconcile,
    close: action === a.closePeriod,
  };
}

/** Bramka na kafelku: ERROR zatrzymuje; WARNING – potwierdzenie albo informacja; zatwierdzenie ręczne; warunek wykonania. */
export function gateText(step: RunStepView, a: RunActionNames): string {
  const k = kind(step, a);
  const base = k.approvalAction || step.approval ? 'czeka na zatwierdzenie'
    : k.checks ? `WARNING: ${step.warningGate.toLowerCase()}`
    : k.reconcile ? 'WARNING: potwierdzenie · bez przypisania w przebiegu zamykającym – ERROR'
    : k.startEtc ? 'czeka na estymacje CAM-ów (brakujące – potwierdzenie)'
    : 'stały – konfiguracja programu';
  return base + (k.etc || k.startEtc ? ` · ${step.condition.toLowerCase()}` : k.close ? ` · ${CLOSING.toLowerCase()}` : '');
}

/** Polska odmiana „reguła”. */
export function rulesWord(n: number): string {
  return n === 1 ? 'reguła' : n % 10 >= 2 && n % 10 <= 4 && Math.floor(n / 10) % 10 !== 1 ? 'reguły' : 'reguł';
}

/** Zawartość kafelka: liczba zaznaczonych reguł i pierwsze z nich albo opis klocka systemowego. */
export function summary(step: RunStepView, a: RunActionNames): string {
  const k = kind(step, a);
  if (!k.checks) {
    if (k.fixed) return 'klocek predefiniowany';
    if (k.actuals) return 'klocek systemowy – zatwierdzone dane ACTUALS w strukturze programu';
    if (k.startEtc) return `klocek systemowy – powiadomienie CAM-ów, czeka na ich estymacje; cykl ${step.condition === CLOSING ? 'miesięczny' : 'tygodniowy'}`;
    if (k.etc) return `klocek systemowy – Finanse zatwierdzają ETC CAM-ów; cykl ${step.condition === CLOSING ? 'miesięczny' : 'tygodniowy'}${step.notify ? '; powiadomienie CAM-ów' : ''}`;
    if (k.close) return 'klocek systemowy – zatwierdzenie zamyka okres i zamraża uruchomienie';
    if (k.reconcile) return 'klocek systemowy – koszt do WP, CAM i Cost Category jak w strukturze; suma kontrolna';
    return '';
  }
  const n = step.rules.length;
  return n === 0 ? 'brak reguł – zaznacz' : `${n} ${rulesWord(n)}: ${step.rules.slice(0, 3).join(', ')}${n > 3 ? '…' : ''}`;
}

/** Pierwsza wolna nazwa: basis, basis 2, basis 3… (bez względu na wielkość liter). */
export function nextName(basis: string, taken: string[]): string {
  const names = new Set(taken.map((n) => n.trim().toLowerCase()));
  for (let i = 1; i < 100; i++) {
    const name = i === 1 ? basis : `${basis} ${i}`;
    if (!names.has(name.toLowerCase())) return name;
  }
  return basis;
}

/** Nowy etap z klocka: przed Zamknięciem okresu (zostaje ostatnie); zwraca etapy i indeks nowego. */
export function insertStep(steps: RunStepView[], step: RunStepView, a: RunActionNames): { steps: RunStepView[]; index: number } {
  const close = steps.findIndex((s) => s.action === a.closePeriod);
  const index = step.action !== a.closePeriod && close >= 0 ? close : steps.length;
  return { steps: [...steps.slice(0, index), step, ...steps.slice(index)], index };
}

/** Przesunięcie etapu o delta – tylko między etapami niestałymi. */
export function canMove(steps: RunStepView[], index: number, delta: number): boolean {
  const target = index + delta;
  return !steps[index]?.fixed && target >= 0 && target < steps.length && !steps[target]!.fixed;
}

export function move<T>(list: T[], index: number, delta: number): T[] {
  const next = [...list];
  const [item] = next.splice(index, 1);
  next.splice(index + delta, 0, item!);
  return next;
}

/** Etap do RunTemplates.Save – tylko pola RunStepInput (C# odrzuca nieznane pola, np. „fixed”). */
export function stepInput({ name, action, warningGate, approval, description, condition, notify, rules }: RunStepView): RunStepInput {
  return { name, action, warningGate, approval, description, condition, notify, rules };
}
