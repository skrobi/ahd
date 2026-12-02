import { useBridgeEvent, useBridgeQuery } from '../../bridge/hooks';
import { useUserSetting } from '../../settings/userSettings';
import { Alert, Button, LoadingIndicator, PageHeader } from '../../ui/components';
import { AttentionPanel } from './AttentionPanel';
import { EventsPanel } from './EventsPanel';
import { PhaseCards } from './PhaseCards';
import './dashboard.css';

/**
 * Pulpit (F07) – ekran webowy modułu Dashboard. Dane: Dashboard.GetOverview (te same co ekran WPF); przejście z karty –
 * Shell.Navigate; „Rozwiązane” – Dashboard.ResolveProblem. Odświeżenie: przycisk i powrót na ekran (Screen.Activated).
 */
export function DashboardScreen() {
  const overview = useBridgeQuery('Dashboard.GetOverview');
  useBridgeEvent('Screen.Activated', overview.reload);
  const data = overview.data;
  // Zwinięte panele – zapamiętane dla użytkownika (App.SaveSetting).
  const [cardsCollapsed, setCardsCollapsed] = useUserSetting('panels.cards.collapsed', false);
  const [attentionCollapsed, setAttentionCollapsed] = useUserSetting('panels.attention.collapsed', false);
  const [eventsCollapsed, setEventsCollapsed] = useUserSetting('panels.events.collapsed', false);
  const readAt = data ? new Date(data.readAt).toLocaleTimeString('pl-PL', { hour: '2-digit', minute: '2-digit' }) : null;

  return (
    <div className="ui-page dashboard">
      <PageHeader
        title="Pulpit"
        subtitle={data ? <span className="dashboard__eyebrow">{data.eyebrow}</span> : undefined}
        actions={
          <>
            {overview.loading && data ? <LoadingIndicator inline label="Odświeżanie…" /> : readAt && <span className="muted">Stan z {readAt}</span>}
            <Button icon="refresh" onClick={overview.reload} busy={overview.loading}>
              Odśwież
            </Button>
          </>
        }
      />
      {overview.error && (
        <Alert tone="error" title="Nie udało się odczytać danych z bazy" action={<Button onClick={overview.reload}>Ponów</Button>}>
          {overview.error.message}
        </Alert>
      )}
      {!data && overview.loading && <LoadingIndicator label="Wczytywanie pulpitu…" />}
      {data && (
        <div className="dashboard__body">
          <PhaseCards cards={data.cards} collapsed={cardsCollapsed} onToggle={() => setCardsCollapsed(!cardsCollapsed)} />
          <div className={`dashboard__panels${attentionCollapsed && eventsCollapsed ? ' is-all-collapsed' : ''}`}>
            <AttentionPanel
              problems={data.attention}
              onChanged={overview.reload}
              collapsed={attentionCollapsed}
              onToggle={() => setAttentionCollapsed(!attentionCollapsed)}
            />
            <EventsPanel events={data.events} collapsed={eventsCollapsed} onToggle={() => setEventsCollapsed(!eventsCollapsed)} />
          </div>
        </div>
      )}
    </div>
  );
}
