// Metody wspólne każdego ekranu – app/src/Shared/Utils/Web/CommonBridgeMethods.cs.

/** AppInfo.cs */
export type AppInfo = {
  appVersion: string;
  environment: string;
  user: string;
  database: string;
  screen: string;
  webViewVersion: string;
};

/** WebLogEntry.cs */
export type WebLogEntry = { level: 'info' | 'warning' | 'error'; message: string; detail?: string | null };

export type AppMethods = {
  'App.GetInfo': { params: void; result: AppInfo };
  'App.Log': { params: WebLogEntry; result: boolean };
  /** Przejście do ekranu modułu (stary WPF albo nowy) – klucz z ModuleKeys.cs. */
  'Shell.Navigate': { params: { moduleKey: string }; result: boolean };
  /** Ustawienia widoku użytkownika dla tego ekranu (np. zwinięte panele) – src/settings/userSettings.ts. */
  'App.GetSettings': { params: void; result: Record<string, unknown> };
  'App.SaveSetting': { params: { key: string; value: unknown }; result: boolean };
};

export type AppEvents = {
  /** Powrót na ekran w menu aplikacji (ekran zachowuje stan – może odświeżyć dane). */
  'Screen.Activated': { screen: string };
};

/** Klucze modułów – app/src/Shared/Models/ModuleKeys.cs. */
export const ModuleKeys = {
  dashboard: 'dashboard',
  import: 'import',
  masterData: 'master-data',
  projects: 'projects',
  cam: 'cam',
  runs: 'runs',
  administration: 'administration',
  diagnostics: 'diagnostics',
  webPreview: 'web-preview',
} as const;
