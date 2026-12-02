import { bridge } from '../../bridge/bridge';
import { ModuleKeys } from '../../bridge/contracts/app';
import { useBridgeEvent, useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, Fields, LoadingIndicator, useNotify } from '../../ui/components';

const targets = [
  { key: ModuleKeys.dashboard, label: 'Pulpit' },
  { key: ModuleKeys.import, label: 'Import RABIT' },
  { key: ModuleKeys.diagnostics, label: 'Diagnostyka' },
];

export function OverviewView() {
  const info = useBridgeQuery('App.GetInfo');
  const { notify, notifyError } = useNotify();
  useBridgeEvent('Screen.Activated', () => notify({ tone: 'info', title: 'Powrót na ekran', message: 'Ekran zachował stan – zdarzenie Screen.Activated z C#.' }));

  const go = (key: string) => bridge().call('Shell.Navigate', { moduleKey: key }).catch((error) => notifyError('Przejście nie powiodło się', error));

  return (
    <div className="ui-stack">
      <section className="ui-card ui-card__body">
        <h2>Połączenie z aplikacją</h2>
        {info.loading && <LoadingIndicator label="Pytanie C# o kontekst aplikacji (App.GetInfo)…" />}
        {info.error && (
          <Alert tone="error" title="Brak odpowiedzi C#" action={<Button onClick={info.reload}>Ponów</Button>}>
            {info.error.message}
          </Alert>
        )}
        {info.data && (
          <Fields
            fields={[
              { label: 'Wersja aplikacji', value: info.data.appVersion },
              { label: 'Środowisko', value: info.data.environment },
              { label: 'Użytkownik', value: info.data.user },
              { label: 'Baza danych', value: info.data.database },
              { label: 'Ekran (moduł)', value: <span className="mono">{info.data.screen}</span> },
              { label: 'WebView2 Runtime', value: info.data.webViewVersion },
              { label: 'Kanał mostka', value: bridge().transportName },
            ]}
          />
        )}
      </section>

      <section className="ui-card ui-card__body">
        <h2>Przejścia między ekranami</h2>
        <p className="muted" style={{ marginTop: 0 }}>
          Nowe i stare ekrany są w tym samym oknie. Przycisk wywołuje <span className="mono">Shell.Navigate</span> – powłoka WPF przełącza ekran
          jak po kliknięciu w menu; ten ekran zachowuje stan.
        </p>
        <div className="ui-row">
          {targets.map((target) => (
            <Button key={target.key} icon="external" onClick={() => go(target.key)}>
              {target.label}
            </Button>
          ))}
        </div>
      </section>

      <section className="ui-card ui-card__body">
        <h2>Zasady</h2>
        <ul style={{ margin: 0, paddingLeft: 18 }}>
          <li>Ekran nie ma dostępu do SQL ani plików – wywołuje tylko metody zarejestrowane przez moduł C# (biała lista).</li>
          <li>Dane są typowanymi rekordami C# przesyłanymi jako JSON; długie operacje raportują postęp zdarzeniami.</li>
          <li>Zasoby ekranu są wbudowane w PZL-EV.exe – bez serwera HTTP i bez plików obok exe.</li>
          <li>Każde wywołanie trafia do logu aplikacji (metoda, czas, wynik); błędy ekranu – także.</li>
        </ul>
      </section>
    </div>
  );
}
