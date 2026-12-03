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

/** ShellMenu.cs – pozycja menu: route – trasa ekranu modułu (App.tsx), np. „dictionaries”. */
export type ShellModule = { key: string; label: string; badge: string | null; route: string };

/** ShellMenu.cs – powłoka: pasek środowiska, menu modułów (kolejność z Shell/ModuleCatalog.cs), stopka. */
export type ShellMenu = { environment: string; user: string; appVersion: string; database: string; modules: ShellModule[] };

export type AppMethods = {
  'App.GetInfo': { params: void; result: AppInfo };
  'App.Log': { params: WebLogEntry; result: boolean };
  /** Menu powłoki (ekran „shell”) – przejścia między modułami: src/shell/modules.ts (openModule). */
  'Shell.GetMenu': { params: void; result: ShellMenu };
  /** Ustawienia widoku użytkownika dla tego ekranu (np. zwinięte panele) – src/settings/userSettings.ts. */
  'App.GetSettings': { params: void; result: Record<string, unknown> };
  'App.SaveSetting': { params: { key: string; value: unknown }; result: boolean };
};

export type AppEvents = Record<never, never>;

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
