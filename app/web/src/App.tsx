import { RouterProvider, Routes, type Route } from './router/router';
import { AdministrationScreen } from './screens/administration/AdministrationScreen';
import { CamScreen } from './screens/cam/CamScreen';
import { DashboardScreen } from './screens/dashboard/DashboardScreen';
import { DiagnosticsScreen } from './screens/diagnostics/DiagnosticsScreen';
import { DictionariesScreen } from './screens/dictionaries/DictionariesScreen';
import { FormulasView } from './screens/dictionaries/formulas/FormulasView';
import { P1sView } from './screens/dictionaries/p1s/P1sView';
import { ImportScreen } from './screens/import/ImportScreen';
import { AcwpScreen } from './screens/projects/acwp/AcwpScreen';
import { ProjectScreen } from './screens/projects/ProjectScreen';
import { ProjectsScreen } from './screens/projects/ProjectsScreen';
import { WizardScreen } from './screens/projects/wizard/WizardScreen';
import { PreviewScreen } from './screens/preview/PreviewScreen';
import { RunsScreen } from './screens/runs/RunsScreen';
import { NotFound } from './screens/NotFound';
import { Shell } from './shell/Shell';
import { ErrorBoundary, NotificationProvider } from './ui/components';

/**
 * Trasy ekranów webowych. Moduł C# podaje trasę główną swojego ekranu (IModule.Route, np. „preview” – #/preview) – pozycja menu
 * powłoki; widoki ekranu to podtrasy (pierwszy człon adresu wskazuje moduł, do którego idą wywołania mostka – shell/modules.ts).
 * Nowy ekran: folder src/screens/<ekran>/ i wpis tutaj.
 */
const routes: Route[] = [
  { pattern: '/administration', render: () => <AdministrationScreen tab="definitions" /> },
  { pattern: '/administration/parsers', render: () => <AdministrationScreen tab="parsers" /> },
  { pattern: '/administration/locations', render: () => <AdministrationScreen tab="locations" /> },
  { pattern: '/cam', render: () => <CamScreen tab="estimates" /> },
  { pattern: '/cam/progress', render: () => <CamScreen tab="progress" /> },
  { pattern: '/cam/results', render: () => <CamScreen tab="results" /> },
  { pattern: '/dashboard', render: () => <DashboardScreen /> },
  { pattern: '/diagnostics', render: () => <DiagnosticsScreen /> },
  { pattern: '/dictionaries', render: () => <DictionariesScreen /> },
  { pattern: '/dictionaries/formulas', render: () => <FormulasView /> },
  { pattern: '/dictionaries/p1s', render: () => <P1sView /> },
  { pattern: '/import', render: () => <ImportScreen view={{ kind: 'sources' }} /> },
  { pattern: '/import/history', render: () => <ImportScreen view={{ kind: 'history' }} /> },
  { pattern: '/import/history/:id', render: ({ id }) => <ImportScreen view={{ kind: 'batch', batchId: Number(id) }} /> },
  { pattern: '/projects', render: () => <ProjectsScreen /> },
  { pattern: '/projects/new', render: () => <WizardScreen /> },
  { pattern: '/projects/:code', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="indicators" /> },
  { pattern: '/projects/:code/structure', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="structure" /> },
  { pattern: '/projects/:code/reports', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="reports" /> },
  { pattern: '/projects/:code/dictionaries', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="dictionaries" /> },
  { pattern: '/projects/:code/configuration', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="configuration" /> },
  { pattern: '/projects/:code/run', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="run" /> },
  { pattern: '/runs', render: () => <RunsScreen tab="templates" /> },
  { pattern: '/runs/rules', render: () => <RunsScreen tab="rules" /> },
  { pattern: '/projects/:code/acwp', render: ({ code }) => <AcwpScreen code={code ?? ''} /> },
  { pattern: '/projects/:code/folders', render: ({ code }) => <ProjectScreen code={code ?? ''} tab="folders" /> },
  { pattern: '/preview', render: () => <PreviewScreen view="overview" /> },
  { pattern: '/preview/:view', render: ({ view }) => <PreviewScreen view={view ?? 'overview'} /> },
];

export function App() {
  return (
    <NotificationProvider>
      <RouterProvider>
        <Shell>
          <div style={{ height: '100%', padding: '2px 4px 0', overflow: 'auto' }}>
            <ErrorBoundary>
              <Routes routes={routes} fallback={<NotFound />} />
            </ErrorBoundary>
          </div>
        </Shell>
      </RouterProvider>
    </NotificationProvider>
  );
}
