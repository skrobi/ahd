import { afterEach, describe, expect, it, vi } from 'vitest';
import { Bridge } from './bridge';
import { BridgeError, type Transport } from './types';

/** Kanał testowy: zapisuje wysłane wiadomości, odpowiedź podaje test. */
function fakeTransport() {
  const sent: Array<Record<string, unknown>> = [];
  let receive: (message: string) => void = () => undefined;
  const transport: Transport = {
    name: 'test',
    send: (message) => sent.push(JSON.parse(message) as Record<string, unknown>),
    subscribe: (handler) => {
      receive = handler;
    },
  };
  return { transport, sent, reply: (message: object) => receive(JSON.stringify(message)), raw: (message: string) => receive(message) };
}

afterEach(() => vi.useRealTimers());

describe('Bridge', () => {
  it('wysyła kopertę żądania i zwraca wynik odpowiedzi', async () => {
    const { transport, sent, reply } = fakeTransport();
    const bridge = new Bridge(transport);
    const result = bridge.call('Preview.StartTask', { steps: 3 });
    expect(sent[0]).toEqual({ kind: 'request', id: 'r1', method: 'Preview.StartTask', params: { steps: 3 } });
    reply({ kind: 'response', id: 'r1', ok: true, result: { taskId: 'demo-1' } });
    await expect(result).resolves.toEqual({ taskId: 'demo-1' });
    expect(bridge.pendingCount).toBe(0);
  });

  it('metoda bez parametrów wysyła params null', () => {
    const { transport, sent } = fakeTransport();
    void new Bridge(transport).call('App.GetInfo').catch(() => undefined);
    expect(sent[0]?.params).toBeNull();
  });

  it('błąd odpowiedzi to BridgeError z kodem i metodą', async () => {
    const { transport, reply } = fakeTransport();
    const call = new Bridge(transport).call('Preview.Fail');
    reply({ kind: 'response', id: 'r1', ok: false, error: { code: 'DemoError', message: 'Błąd' } });
    const error = await call.catch((e: unknown) => e);
    expect(error).toBeInstanceOf(BridgeError);
    expect(error).toMatchObject({ code: 'DemoError', message: 'Błąd', method: 'Preview.Fail' });
  });

  it('anulowanie wysyła cancel i odrzuca z Cancelled; spóźniona odpowiedź ignorowana', async () => {
    const { transport, sent, reply } = fakeTransport();
    const bridge = new Bridge(transport);
    const controller = new AbortController();
    const call = bridge.call('Preview.GetRows', undefined, { signal: controller.signal });
    controller.abort();
    await expect(call).rejects.toMatchObject({ code: 'Cancelled' });
    expect(sent[1]).toEqual({ kind: 'cancel', id: 'r1' });
    reply({ kind: 'response', id: 'r1', ok: true, result: [] });
    expect(bridge.pendingCount).toBe(0);
  });

  it('limit czasu', async () => {
    vi.useFakeTimers();
    const { transport, sent } = fakeTransport();
    const call = new Bridge(transport).call('App.GetInfo', undefined, { timeoutMs: 1000 });
    vi.advanceTimersByTime(1001);
    await expect(call).rejects.toMatchObject({ code: 'Timeout' });
    expect(sent[1]).toEqual({ kind: 'cancel', id: 'r1' });
  });

  it('zdarzenia trafiają do subskrybentów do wyrejestrowania', () => {
    const { transport, reply } = fakeTransport();
    const bridge = new Bridge(transport);
    const seen: number[] = [];
    const off = bridge.on('Preview.Progress', (p) => seen.push(p.step));
    reply({ kind: 'event', event: 'Preview.Progress', payload: { taskId: 't', step: 1, steps: 2, message: '' } });
    off();
    reply({ kind: 'event', event: 'Preview.Progress', payload: { taskId: 't', step: 2, steps: 2, message: '' } });
    expect(seen).toEqual([1]);
  });

  it('niepoprawna wiadomość nie przerywa działania', () => {
    const { transport, reply, raw } = fakeTransport();
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
    const bridge = new Bridge(transport);
    const call = bridge.call('App.GetInfo', undefined, { timeoutMs: 50 });
    raw('{nie json');
    reply({ kind: 'response', id: 'inny', ok: true, result: null });
    expect(warn).toHaveBeenCalled();
    expect(bridge.pendingCount).toBe(1);
    warn.mockRestore();
    void call.catch(() => undefined);
  });
});

describe('Bridge – moduł ekranu', () => {
  it('wywołanie i anulowanie niosą klucz aktywnego modułu, Shell.* – powłokę', () => {
    const { transport, sent } = fakeTransport();
    let active = 'projects';
    const bridge = new Bridge(transport, () => active);
    const controller = new AbortController();
    void bridge.call('Projects.GetList', undefined, { signal: controller.signal }).catch(() => undefined);
    active = 'cam';
    controller.abort();
    void bridge.call('Shell.GetMenu').catch(() => undefined);
    expect(sent[0]).toMatchObject({ kind: 'request', screen: 'projects', method: 'Projects.GetList' });
    expect(sent[1]).toEqual({ kind: 'cancel', id: 'r1', screen: 'projects' });
    expect(sent[2]).toMatchObject({ kind: 'request', screen: 'shell', method: 'Shell.GetMenu' });
  });

  it('zdarzenie innego modułu nie trafia do aktywnego ekranu', () => {
    const { transport, reply } = fakeTransport();
    const bridge = new Bridge(transport, () => 'dashboard');
    const seen: string[] = [];
    bridge.on('Projects.RunFinished', (p) => seen.push(p.code));
    reply({ kind: 'event', event: 'Projects.RunFinished', screen: 'projects', payload: { code: 'projects' } });
    reply({ kind: 'event', event: 'Projects.RunFinished', screen: 'dashboard', payload: { code: 'dashboard' } });
    reply({ kind: 'event', event: 'Projects.RunFinished', payload: { code: 'atrapa' } });
    expect(seen).toEqual(['dashboard', 'atrapa']);
  });
});
