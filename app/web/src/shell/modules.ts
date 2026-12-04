// Moduły w powłoce webowej (bez Reacta – testy: modules.test.ts): który moduł pokazuje bieżący adres (#/trasa), przejście do
// modułu z zapamiętanym widokiem. Klucz aktywnego modułu kieruje wywołania mostka do metod tego modułu w C# (Bridge, screen).
import type { ShellModule } from '../bridge/contracts/app';
import { SHELL_SCREEN } from '../bridge/bridge';

let modules: ShellModule[] = [];
let active: string | undefined;
/** Ostatni adres każdego modułu – powrót z menu do tego samego widoku (np. ekranu programu). */
const hashes = new Map<string, string>();
const listeners = new Set<() => void>();

const firstSegment = (path: string) => path.replace(/^#?\/?/, '').split(/[/?]/)[0] ?? '';

/** Moduł adresu: pierwszy człon ścieżki = trasa modułu („/projects/PAF/acwp” → Programy); undefined – adres spoza modułów. */
export function moduleOf(path: string): ShellModule | undefined {
  const segment = firstSegment(path);
  return modules.find((m) => m.route === segment);
}

/** Moduły z menu (Shell.GetMenu) – przed pierwszym renderem ekranów. */
export function setModules(list: ShellModule[]): void {
  modules = list;
  track(window.location.hash);
}

/** Zmiana adresu: aktywny moduł i zapamiętany adres; adres spoza modułów – aktywny bez zmian. */
export function track(hash: string): void {
  const module = moduleOf(hash);
  if (!module) return;
  hashes.set(module.key, hash);
  if (active !== module.key) {
    active = module.key;
    listeners.forEach((listener) => listener());
  }
}

/** Klucz modułu aktywnego ekranu; przed wyborem modułu – powłoka. */
export function activeScreen(): string {
  return active ?? SHELL_SCREEN;
}

export function activeModule(): string | undefined {
  return active;
}

export function subscribeModule(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** Przejście do modułu (menu, karta Pulpitu): ostatni widok modułu albo jego ekran główny; false – nieznany moduł. */
export function openModule(key: string): boolean {
  const module = modules.find((m) => m.key === key);
  if (!module) return false;
  const target = hashes.get(key) ?? `#/${module.route}`;
  if (window.location.hash !== target) window.location.hash = target;
  return true;
}

/** Nasłuch zmian adresu – raz przy starcie (przed ekranami: wywołania nowego ekranu idą już do jego modułu). */
export function startTracking(): void {
  window.addEventListener('hashchange', () => track(window.location.hash));
}

/** Tylko testy. */
export function resetModules(): void {
  modules = [];
  active = undefined;
  hashes.clear();
  listeners.clear();
}
