import type { MockHandler } from './mockTransport';

// Ustawienia w atrapie – w pamięci przeglądarki (localStorage, gdy dostępny).
const SETTINGS = 'pzl-ev-podglad-ustawienia';
function loadSettings(): Record<string, unknown> {
  try {
    return JSON.parse(localStorage.getItem(SETTINGS) ?? '{}') as Record<string, unknown>;
  } catch {
    return {};
  }
}
const settings = loadSettings();

export const appMocks: Record<string, MockHandler> = {
  'App.GetInfo': () => ({
    appVersion: '0.60.0-dev',
    environment: 'DEV',
    user: 'PZL\\programista',
    database: 'Baza: atrapa w przeglądarce',
    screen: 'web-preview',
    webViewVersion: 'brak (przeglądarka)',
  }),
  'App.Log': (params) => {
    console.info('[App.Log]', params);
    return true;
  },
  'App.GetSettings': () => settings,
  'App.SaveSetting': (params) => {
    const { key, value } = params as { key: string; value: unknown };
    settings[key] = value;
    try {
      localStorage.setItem(SETTINGS, JSON.stringify(settings));
    } catch {
      // bez localStorage – tylko do zamknięcia podglądu
    }
    return true;
  },
  'Shell.Navigate': (params) => {
    const { moduleKey } = params as { moduleKey: string };
    window.alert(`PZL-EV.exe przeszłoby do ekranu „${moduleKey}” (w przeglądarce – tylko komunikat).`);
    return true;
  },
};
