import { describe, expect, it } from 'vitest';
import { Bridge, setBridge } from '../bridge/bridge';
import type { Transport } from '../bridge/types';
import { loadUserSettings, setUserSetting } from './userSettings';

/** Kanał odpowiadający od razu: App.GetSettings – zapisane ustawienia, App.SaveSetting – zapis. */
function settingsTransport(stored: Record<string, unknown>) {
  const saved: Array<{ key: string; value: unknown }> = [];
  let receive: (m: string) => void = () => undefined;
  const transport: Transport = {
    name: 'test',
    subscribe: (h) => {
      receive = h;
    },
    send: (raw) => {
      const m = JSON.parse(raw) as { kind: string; id: string; method: string; params: { key: string; value: unknown } };
      if (m.kind !== 'request') return;
      if (m.method === 'App.SaveSetting') saved.push(m.params);
      const result = m.method === 'App.GetSettings' ? stored : true;
      queueMicrotask(() => receive(JSON.stringify({ kind: 'response', id: m.id, ok: true, result })));
    },
  };
  return { transport, saved };
}

describe('ustawienia widoku użytkownika', () => {
  it('wczytuje zapisane ustawienia i zapisuje zmianę przez mostek', async () => {
    const { transport, saved } = settingsTransport({ 'panels.events.collapsed': true });
    setBridge(new Bridge(transport));
    await loadUserSettings();

    setUserSetting('panels.cards.collapsed', true);
    await new Promise((r) => setTimeout(r, 0));

    expect(saved).toEqual([{ key: 'panels.cards.collapsed', value: true }]);
  });

  it('brak odpowiedzi – wartości domyślne, bez błędu', async () => {
    const transport: Transport = { name: 'cisza', subscribe: () => undefined, send: () => undefined };
    setBridge(new Bridge(transport));
    const original = console.error;
    console.error = () => undefined;
    await expect(loadUserSettings()).resolves.toBeUndefined();
    console.error = original;
  }, 10_000);
});
