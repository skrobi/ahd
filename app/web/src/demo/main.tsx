import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { Bridge, setBridge } from '../bridge/bridge';
import { createMockTransport } from '../bridge/mock';
import { loadUserSettings } from '../settings/userSettings';
import '../ui/styles.css';
import './demo.css';
import { DemoShell, shellNavigate, showWpfPage } from './DemoShell';

/**
 * Podgląd do akceptacji poza aplikacją (npm run build:demo → jeden plik HTML): ekrany webowe na atrapie C# z danymi
 * testowymi w kopii powłoki PZL-EV (pasek środowiska, menu modułów). Ekrany WPF – zaślepka. Nie trafia do PZL-EV.exe.
 */
window.history.replaceState(null, '', '#/dashboard');
setBridge(
  new Bridge(
    createMockTransport({
      'Projects.OpenClassic': (params) => {
        const { code, tab } = params as { code: string; tab: string };
        const names: Record<string, string> = { structure: 'Struktura', dictionaries: 'Słowniki programu', configuration: 'Konfiguracja', run: 'Przebieg' };
        showWpfPage(`Program ${code} – ${names[tab] ?? tab}`, `ekran programu WPF na zakładce ${names[tab] ?? tab}; przycisk „← Program ${code}” wraca do nowego ekranu programu`);
        return true;
      },
      'Projects.New': () => {
        showWpfPage('Nowy program – kreator', '5 kroków: dane programu, Performance Objectives, słowniki, foldery, podsumowanie');
        return true;
      },
      'Shell.Navigate': (params) => {
        shellNavigate((params as { moduleKey: string }).moduleKey);
        return true;
      },
    }),
  ),
);
void loadUserSettings().then(() =>
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <DemoShell />
  </StrictMode>,
));
