import { useBridgeEvent, useBridgeQuery } from '../../bridge/hooks';
import { Alert, Button, LoadingIndicator, PageHeader, Sidebar, type SidebarItem } from '../../ui/components';
import { RulesView } from './RulesView';
import { TemplatesView } from './TemplatesView';
import '../administration/administration.css';
import './runs.css';

export type RunsTab = 'templates' | 'rules';

/**
 * Przebiegi – ekran webowy modułu Runs (dotąd ekran WPF): szablony przebiegów z etapami w kafelkach (#/runs) i reguły walidacji
 * w SQL z testem na programie (#/runs/rules). Dane i zapis – RunTemplates.* i RunRules.* (RunTemplateService: walidacja, historia).
 */
export function RunsScreen({ tab }: { tab: RunsTab }) {
  const q = useBridgeQuery('RunTemplates.Get');
  useBridgeEvent('Screen.Activated', q.reload);
  const items: SidebarItem[] = [
    { key: 'templates', label: 'Szablony', to: '/runs', icon: 'layers', badge: q.data?.templates.length },
    { key: 'rules', label: 'Reguły walidacji', to: '/runs/rules', icon: 'check', badge: q.data?.rules.length },
  ];
  return (
    <div className="ui-page adm runs">
      <PageHeader title="Przebiegi" subtitle="Szablony przebiegów (etapy, bramki, zatwierdzenia) i reguły walidacji w SQL." />
      <Sidebar items={items} active={tab} label="Widoki przebiegów" horizontal />
      {q.error && (
        <Alert tone="error" title="Nie udało się wczytać szablonów" action={<Button onClick={q.reload}>Ponów</Button>}>
          {q.error.message}
        </Alert>
      )}
      {!q.data && q.loading && <LoadingIndicator label="Wczytywanie szablonów i reguł…" />}
      {q.data && tab === 'templates' && <TemplatesView data={q.data} reload={q.reload} />}
      {q.data && tab === 'rules' && <RulesView data={q.data} reload={q.reload} />}
    </div>
  );
}
