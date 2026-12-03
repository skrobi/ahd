import { useCallback, useSyncExternalStore } from 'react';
import { bridge, logError } from '../bridge/bridge';
import { activeScreen } from '../shell/modules';

/**
 * Ustawienia widoku zapamiętywane dla użytkownika (C#: App.GetSettings / App.SaveSetting, plik w profilu Windows –
 * FileUserSettings) – osobno dla każdego modułu (klucz modułu w kopercie mostka). Wczytywane raz na moduł, przed pierwszym
 * renderem jego ekranu (powłoka: loadUserSettings; brak dostępu – wartości domyślne), zapis w tle. Klucze w zakresie
 * modułu, np. „panels.events”.
 */
const values = new Map<string, Record<string, unknown>>();
const listeners = new Set<() => void>();

/** Ustawienia modułu aktywnego ekranu (raz na moduł). */
export async function loadUserSettings(): Promise<void> {
  const screen = activeScreen();
  if (values.has(screen)) return;
  try {
    values.set(screen, (await bridge().call('App.GetSettings', undefined, { timeoutMs: 3000 })) ?? {});
  } catch (error) {
    logError('Ustawienia widoku niedostępne – wartości domyślne', error);
    values.set(screen, {});
  }
  listeners.forEach((listener) => listener());
}

export function userSettingsLoaded(): boolean {
  return values.has(activeScreen());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function setUserSetting(key: string, value: unknown): void {
  const screen = activeScreen();
  values.set(screen, { ...(values.get(screen) ?? {}), [key]: value });
  listeners.forEach((listener) => listener());
  bridge()
    .call('App.SaveSetting', { key, value })
    .catch((error) => logError(`Ustawienie ${key} nie zapisane`, error));
}

/** Wartość ustawienia (typ jak wartość domyślna) i funkcja zmiany zapisująca ją dla użytkownika. */
export function useUserSetting<T>(key: string, fallback: T): [T, (value: T) => void] {
  const stored = useSyncExternalStore(subscribe, () => values.get(activeScreen())?.[key]);
  const value = stored === undefined || typeof stored !== typeof fallback ? fallback : (stored as T);
  const set = useCallback((next: T) => setUserSetting(key, next), [key]);
  return [value, set];
}
