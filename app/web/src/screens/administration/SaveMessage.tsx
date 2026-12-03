import type { ConfigSaveResult } from '../../bridge/contracts/administration';
import { Alert } from '../../ui/components';

/** Wynik zapisu konfiguracji: komunikat i błędy walidacji (jak komunikat pod formularzem ekranu WPF). */
export function SaveMessage({ result }: { result: ConfigSaveResult | string | null }) {
  if (!result) return null;
  if (typeof result === 'string') return <Alert tone="info">{result}</Alert>;
  return (
    <Alert tone={result.success ? 'ok' : 'error'} title={result.message}>
      {result.issues.length > 0 && (
        <ul className="adm-issues">
          {result.issues.map((i, k) => (
            <li key={k}>{i.message}</li>
          ))}
        </ul>
      )}
    </Alert>
  );
}

export const yesNo = (value: boolean) => (value ? 'tak' : 'nie');
