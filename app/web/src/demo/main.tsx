import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { Bridge, setBridge } from '../bridge/bridge';
import { createMockTransport } from '../bridge/mock';
import { loadUserSettings } from '../settings/userSettings';
import '../ui/styles.css';
import './demo.css';
import { DemoShell, shellNavigate } from './DemoShell';

/**
 * Podgląd do akceptacji poza aplikacją (npm run build:demo → jeden plik HTML): ekrany webowe na atrapie C# z danymi
 * testowymi w kopii powłoki PZL-EV (pasek środowiska, menu modułów). Ekrany WPF – zaślepka. Nie trafia do PZL-EV.exe.
 */
window.history.replaceState(null, '', '#/dashboard');
setBridge(
  new Bridge(
    createMockTransport({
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
