// Koperty mostka WebView2 ↔ C# – jak w app/src/Shared/Utils/Web/BridgeRouter.cs; screen – klucz modułu, do którego trafia
// wywołanie (ScreenDispatcher.cs: każdy moduł ma własną białą listę metod), „shell” – powłoka (menu).

export type BridgeRequest = { kind: 'request'; id: string; screen?: string; method: string; params?: unknown };
export type BridgeCancel = { kind: 'cancel'; id: string; screen?: string };
export type BridgeOutgoing = BridgeRequest | BridgeCancel;

export type BridgeErrorInfo = { code: string; message: string };
export type BridgeResponse =
  | { kind: 'response'; id: string; ok: true; result: unknown }
  | { kind: 'response'; id: string; ok: false; error: BridgeErrorInfo };
export type BridgeEvent = { kind: 'event'; event: string; screen?: string; payload: unknown };
export type BridgeIncoming = BridgeResponse | BridgeEvent;

/** Kody wspólne (BridgeErrorCodes.cs) i własne: Timeout, NoHost. */
export const ErrorCodes = {
  BadRequest: 'BadRequest',
  UnknownMethod: 'UnknownMethod',
  InvalidParams: 'InvalidParams',
  Cancelled: 'Cancelled',
  Internal: 'Internal',
  Timeout: 'Timeout',
  NoHost: 'NoHost',
} as const;

/** Błąd wywołania mostka: kod i komunikat dla użytkownika. */
export class BridgeError extends Error {
  readonly code: string;
  readonly method: string;

  constructor(code: string, message: string, method: string) {
    super(message);
    this.name = 'BridgeError';
    this.code = code;
    this.method = method;
  }

  get cancelled(): boolean {
    return this.code === ErrorCodes.Cancelled;
  }
}

/** Kanał wiadomości (tekst JSON): WebView2 albo atrapa w przeglądarce. */
export interface Transport {
  readonly name: string;
  send(message: string): void;
  subscribe(handler: (message: string) => void): void;
}
