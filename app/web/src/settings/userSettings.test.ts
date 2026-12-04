import { describe, expect, it } from 'vitest';
import { Bridge, setBridge } from '../bridge/bridge';
import type { Transport } from '../bridge/types';
import { loadUserSettings, projectSettingKey, setUserSetting } from './userSettings';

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

describe('projectSettingKey', () => {
  it('builds a per-program key accepted by App.SaveSetting ([A-Za-z0-9._-], max 64)', () => {
    expect(projectSettingKey('structure.layout', 'R44-PL')).toBe('structure.layout.R44-PL');
    expect(projectSettingKey('structure.layout', 'M28 Sky/2')).toBe('structure.layout.M28_Sky_2');
    const key = projectSettingKey('structure.layout', 'X'.repeat(100));
    expect(key).toHaveLength(64);
    expect(key).toMatch(/^[A-Za-z][A-Za-z0-9._-]{0,63}$/);
  });
});
