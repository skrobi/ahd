import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { Bridge, logError, setBridge } from './bridge/bridge';
import { webViewTransport } from './bridge/transport';
import { activeScreen, startTracking } from './shell/modules';
import './ui/styles.css';

async function start() {
  // W PZL-EV.exe – kanał WebView2; w przeglądarce (npm run dev) – atrapa C# (tylko tryb DEV, nie trafia do budowy).
  let transport = webViewTransport();
  if (!transport && import.meta.env.DEV) {
    const { createMockTransport } = await import('./bridge/mock');
    transport = createMockTransport();
  }
  const root = createRoot(document.getElementById('root')!);
  if (!transport) {
    root.render(<p style={{ padding: 24 }}>Ten ekran działa tylko w aplikacji PZL-EV.</p>);
    return;
  }
  startTracking();
  setBridge(new Bridge(transport, activeScreen));
  window.addEventListener('error', (event) => logError('Błąd JavaScript', event.error ?? event.message));
  window.addEventListener('unhandledrejection', (event) => logError('Nieobsłużony błąd', event.reason));
  root.render(
    <StrictMode>
      <App />
    </StrictMode>,
  );
}

void start();
