import type { MockHandler } from './mockTransport';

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
  'Shell.Navigate': (params) => {
    const { moduleKey } = params as { moduleKey: string };
    window.alert(`PZL-EV.exe przeszłoby do ekranu „${moduleKey}” (w przeglądarce – tylko komunikat).`);
    return true;
  },
};
