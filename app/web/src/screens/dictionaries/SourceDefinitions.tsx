import { useBridgeQuery } from '../../bridge/hooks';
import { Alert, LoadingIndicator } from '../../ui/components';

/** Zakładka Konfiguracja ekranu programu: definicje źródeł programu (Administracja) – tylko do odczytu, jak tabela ekranu WPF. */
export function SourceDefinitions({ code }: { code: string }) {
  const query = useBridgeQuery('Projects.GetSourceDefinitions', { code });
  return (
    <section className="dw-sources">
      <h2 className="ui-section-title">Definicje źródeł programu (Administracja)</h2>
      {query.error && <Alert tone="error" title="Nie udało się wczytać definicji źródeł">{query.error.message}</Alert>}
      {!query.data && query.loading && <LoadingIndicator label="Wczytywanie definicji źródeł…" />}
      {query.data && (
        <table>
          <thead>
            <tr><th>Definicja</th><th>Prefiks pliku</th><th>Typ raportu</th><th>Parser</th><th>Aktywna</th></tr>
          </thead>
          <tbody>
            {query.data.map((d) => (
              <tr key={d.code}>
                <td>{d.code}</td><td className="mono">{d.prefix}</td><td>{d.reportType}</td><td>{d.parser}</td><td>{d.active ? 'tak' : 'nie'}</td>
              </tr>
            ))}
            {query.data.length === 0 && <tr><td colSpan={5} className="muted">Brak definicji źródeł.</td></tr>}
          </tbody>
        </table>
      )}
    </section>
  );
}
