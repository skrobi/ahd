import { PageHeader, Sidebar, StatusBadge, type SidebarItem } from '../../ui/components';
import { ComponentsView } from './ComponentsView';
import { ErrorsView } from './ErrorsView';
import { OverviewView } from './OverviewView';
import { TableView } from './TableView';
import { TaskView } from './TaskView';

const items: SidebarItem[] = [
  { key: 'overview', label: 'Przegląd', to: '/preview/overview', icon: 'activity' },
  { key: 'components', label: 'Komponenty', to: '/preview/components', icon: 'grid' },
  { key: 'table', label: 'Lista danych', to: '/preview/table', icon: 'database' },
  { key: 'task', label: 'Operacja w tle', to: '/preview/task', icon: 'layers' },
  { key: 'errors', label: 'Obsługa błędów', to: '/preview/errors', icon: 'alert' },
];

/**
 * Ekran demonstracyjny fundamentu (moduł C# WebPreview): mostek, zdarzenia, routing, design system, błędy.
 * Każdy widok to podtrasa #/preview/<widok>.
 */
export function PreviewScreen({ view }: { view: string }) {
  const active = items.some((item) => item.key === view) ? view : 'overview';
  return (
    <div className="ui-page">
      <PageHeader
        title="Nowy interfejs"
        status={<StatusBadge tone="info" label="podgląd" />}
        subtitle="Ekran demonstracyjny: React w WebView2 w oknie PZL-EV, komunikacja z C# przez kontrolowany mostek i wspólne komponenty kolejnych ekranów."
      />
      <div className="ui-page-body">
        <Sidebar items={items} active={active} label="Widoki podglądu" />
        {/* Lista danych wypełnia wysokość i przewija tylko tabelę; pozostałe widoki przewijają się w całości. */}
        <main className={`ui-grow ${active === 'table' ? '' : 'ui-scroll'}`} style={{ display: 'flex', flexDirection: 'column', minHeight: 0 }}>
          {active === 'overview' && <OverviewView />}
          {active === 'components' && <ComponentsView />}
          {active === 'table' && <TableView />}
          {active === 'task' && <TaskView />}
          {active === 'errors' && <ErrorsView />}
        </main>
      </div>
    </div>
  );
}
