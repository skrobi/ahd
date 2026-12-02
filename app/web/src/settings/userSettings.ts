import { useCallback, useSyncExternalStore } from 'react';
import { bridge, logError } from '../bridge/bridge';

/**
 * Ustawienia widoku zapamiętywane dla użytkownika (C#: App.GetSettings / App.SaveSetting, plik w profilu Windows –
 * FileUserSettings). Wczytywane raz przed pierwszym renderem (brak dostępu – wartości domyślne), zapis w tle.
 * Klucze w zakresie ekranu, np. „panels.events”.
 */
let values: Record<string, unknown> = {};
const listeners = new Set<() => void>();

export async function loadUserSettings(): Promise<void> {
  try {
    values = (await bridge().call('App.GetSettings', undefined, { timeoutMs: 3000 })) ?? {};
  } catch (error) {
    logError('Ustawienia widoku niedostępne – wartości domyślne', error);
    values = {};
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function setUserSetting(key: string, value: unknown): void {
  values = { ...values, [key]: value };
  listeners.forEach((listener) => listener());
  bridge()
    .call('App.SaveSetting', { key, value })
    .catch((error) => logError(`Ustawienie ${key} nie zapisane`, error));
}

/** Wartość ustawienia (typ jak wartość domyślna) i funkcja zmiany zapisująca ją dla użytkownika. */
export function useUserSetting<T>(key: string, fallback: T): [T, (value: T) => void] {
  const stored = useSyncExternalStore(subscribe, () => values[key]);
  const value = stored === undefined || typeof stored !== typeof fallback ? fallback : (stored as T);
  const set = useCallback((next: T) => setUserSetting(key, next), [key]);
  return [value, set];
}
