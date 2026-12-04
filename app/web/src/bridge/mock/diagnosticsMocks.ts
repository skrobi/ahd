import type { DiagnosticsMigrations, DiagnosticsOverview, DiagnosticsPzlProd } from '../contracts/diagnostics';
import { MockError, type MockHandler } from './mockTransport';

// Atrapa Diagnostyki – środowisko, pakiety, migracje (jedna do wykonania) i sprawdzenie PZLPROD.
let pending = true;
let migrating = false;
const migrations = (status?: string): DiagnosticsMigrations => {
  const scripts = ['001_schemat.sql', '002_dane_startowe.sql', '003_parsery.sql', '004_cam.sql'].map((name, i) => {
    const applied = i < 3 || !pending;
    return { name, applied, status: applied ? `wykonana 0${i + 1}.12.2026 09:1${i} · PZL\\admin` : 'do wykonania' };
  });
  const count = scripts.filter((s) => !s.applied).length;
  return { scripts, pending: count, status: status ?? (count === 0 ? 'Wszystkie migracje wykonane.' : `Do wykonania: ${count}.`) };
};
const pzlProd = (status = ''): DiagnosticsPzlProd => ({ connection: 'pzlprod-sql01 / PZLPROD / LOG (konto AD)', available: true, status, flags: [] });

export const diagnosticsMocks: Record<string, MockHandler> = {
  'Diagnostics.Get': (): DiagnosticsOverview => ({
    environment: [
      { label: 'Runtime', value: '.NET 10.0.1 · .NET 10.0.1' },
      { label: 'System', value: 'Microsoft Windows 10.0.22631' },
      { label: 'Uruchomiono z', value: '\\\\fs01\\EV\\PZL-EV\\PZL-EV.exe' },
      { label: 'Konto Windows', value: 'PZL\\anowak' },
      { label: 'Wersja aplikacji', value: '1.4.0' },
      { label: 'Środowisko', value: 'TEST' },
      { label: 'Dane', value: 'MS SQL sql-ev01 / PZL_EV_TEST' },
      { label: 'Korzeń folderów', value: '\\\\fs01\\EV' },
      { label: 'Folder Do_importu', value: '\\\\fs01\\EV\\Do_importu' },
      { label: 'Serwer SQL', value: 'Microsoft SQL Server 2022 (16.0.4135) · Standard Edition · poziom zgodności 160' },
    ],
    packages: [
      { name: 'Dapper', version: '2.1.66', location: 'w bundlu single-file' },
      { name: 'Microsoft.Data.SqlClient', version: '6.0.2', location: 'w bundlu single-file' },
      { name: 'ClosedXML', version: '0.105.0', location: 'w bundlu single-file' },
      { name: 'Serilog', version: '4.3.0', location: 'w bundlu single-file' },
    ],
    migrations: migrations(),
    pzlProd: pzlProd(),
  }),
  'Diagnostics.Migrate': async () => {
    if (migrating) throw new MockError('Refused', 'Migracja już trwa – poczekaj na jej wynik.');
    migrating = true;
    await new Promise((r) => setTimeout(r, 800));
    migrating = false;
    const was = pending;
    pending = false;
    return migrations(was ? 'Wykonano: 004_cam.sql. Uruchom aplikację ponownie, aby wszystkie ekrany pokazały nowe dane.' : 'Brak migracji do wykonania – wszystkie skrypty są już w bazie.');
  },
  'Diagnostics.CheckPzlProd': async () => {
    await new Promise((r) => setTimeout(r, 600));
    return {
      ...pzlProd('LOG.WBS: 18 422 elementów, LOG.WBS_DIC: 311 grup. Aplikacja przyjmuje: LOEKZ niepuste = usunięty; Z_ACTIVE puste, 0 albo N = nieaktywny.'),
      flags: [
        { column: 'Z_ACTIVE', value: 'X', display: 'X', rows: 17_950 },
        { column: 'Z_ACTIVE', value: '', display: '(puste)', rows: 472 },
        { column: 'LOEKZ', value: '', display: '(puste)', rows: 18_301 },
        { column: 'LOEKZ', value: 'X', display: 'X', rows: 121 },
      ],
    };
  },
};
