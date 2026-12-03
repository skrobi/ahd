import type { MockHandler } from './mockTransport';

// Ustawienia w atrapie – w pamięci przeglądarki (localStorage, gdy dostępny), wspólne dla modułów.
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
  // Menu jak Shell/ModuleCatalog.cs (moduły z ekranem).
  'Shell.GetMenu': () => ({
    environment: 'TEST',
    user: 'PZL\\programista',
    appVersion: '0.66.0-dev',
    database: 'Baza: atrapa – dane testowe',
    modules: [
      { key: 'dashboard', label: 'Pulpit', badge: null, route: 'dashboard' },
      { key: 'import', label: 'Import RABIT', badge: null, route: 'import' },
      { key: 'projects', label: 'Programy', badge: null, route: 'projects' },
      { key: 'cam', label: 'CAM', badge: null, route: 'cam' },
      { key: 'runs', label: 'Przebiegi', badge: null, route: 'runs' },
      { key: 'master-data', label: 'Słowniki', badge: null, route: 'dictionaries' },
      { key: 'administration', label: 'Administracja', badge: null, route: 'administration' },
      { key: 'diagnostics', label: 'Diagnostyka', badge: null, route: 'diagnostics' },
      { key: 'web-preview', label: 'Nowy interfejs', badge: null, route: 'preview' },
    ],
  }),
};
