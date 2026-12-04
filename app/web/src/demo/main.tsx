import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from '../App';
import { Bridge, setBridge } from '../bridge/bridge';
import { createMockTransport } from '../bridge/mock';
import { activeScreen, startTracking } from '../shell/modules';
import '../ui/styles.css';

/**
 * Podgląd do akceptacji poza aplikacją (npm run build:demo → jeden plik HTML): aplikacja z powłoką (pasek środowiska, menu
 * modułów) na atrapie C# z danymi testowymi. Nie trafia do PZL-EV.exe.
 */
startTracking();
setBridge(new Bridge(createMockTransport(), activeScreen));
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
