import type { Transport } from './types';

type WebView = {
  postMessage(message: string): void;
  addEventListener(type: 'message', listener: (event: { data: unknown }) => void): void;
};

declare global {
  interface Window {
    chrome?: { webview?: WebView };
  }
}

/** Kanał WebView2 (window.chrome.webview) – dostępny tylko w PZL-EV.exe. */
export function webViewTransport(): Transport | null {
  const webview = window.chrome?.webview;
  if (!webview) return null;
  return {
    name: 'WebView2',
    send: (message) => webview.postMessage(message),
    subscribe: (handler) =>
      webview.addEventListener('message', (event) => {
        if (typeof event.data === 'string') handler(event.data);
      }),
  };
}
