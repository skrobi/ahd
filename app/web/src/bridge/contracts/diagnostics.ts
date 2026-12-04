// Diagnostyka środowiska (dotąd ekran WPF) – app/src/Modules/Diagnostics (Models/DiagnosticsWeb.cs, Services/EnvironmentDiagnostics.cs,
// Services/DiagnosticsApi.cs): wynik testu stosu, migracje bazy, sprawdzenie PZLPROD.

export type DiagnosticsInfo = { label: string; value: string };
export type PackageInfo = { name: string; version: string; location: string };
export type MigrationInfo = { name: string; status: string; applied: boolean };
export type DiagnosticsMigrations = { scripts: MigrationInfo[]; status: string; pending: number };
export type PzlProdFlag = { column: string; value: string; rows: number; display: string };
export type DiagnosticsPzlProd = { connection: string; available: boolean; status: string; flags: PzlProdFlag[] };
export type DiagnosticsOverview = { environment: DiagnosticsInfo[]; packages: PackageInfo[]; migrations: DiagnosticsMigrations; pzlProd: DiagnosticsPzlProd };

export type DiagnosticsMethods = {
  'Diagnostics.Get': { params: void; result: DiagnosticsOverview };
  /** Brakujące skrypty sql/mssql; druga migracja w toku – błąd Refused. */
  'Diagnostics.Migrate': { params: void; result: DiagnosticsMigrations };
  'Diagnostics.CheckPzlProd': { params: void; result: DiagnosticsPzlProd };
};
