import { RouterProvider, Routes, type Route } from './router/router';
import { DashboardScreen } from './screens/dashboard/DashboardScreen';
import { ImportScreen } from './screens/import/ImportScreen';
import { ProjectsScreen } from './screens/projects/ProjectsScreen';
import { PreviewScreen } from './screens/preview/PreviewScreen';
import { NotFound } from './screens/NotFound';
import { ErrorBoundary, NotificationProvider } from './ui/components';

/**
 * Trasy ekranów webowych. Moduł C# otwiera swój ekran trasą główną (WebScreen.Create(…, route)), np. #/preview;
 * widoki ekranu to podtrasy. Nowy ekran: folder src/screens/<ekran>/ i wpis tutaj.
 */
const routes: Route[] = [
  { pattern: '/dashboard', render: () => <DashboardScreen /> },
  { pattern: '/import', render: () => <ImportScreen view={{ kind: 'sources' }} /> },
  { pattern: '/import/history', render: () => <ImportScreen view={{ kind: 'history' }} /> },
  { pattern: '/import/history/:id', render: ({ id }) => <ImportScreen view={{ kind: 'batch', batchId: Number(id) }} /> },
  { pattern: '/projects', render: () => <ProjectsScreen /> },
  { pattern: '/preview', render: () => <PreviewScreen view="overview" /> },
  { pattern: '/preview/:view', render: ({ view }) => <PreviewScreen view={view ?? 'overview'} /> },
];

export function App() {
  return (
    <NotificationProvider>
      <RouterProvider>
        <div style={{ height: '100%', padding: '2px 4px 0', overflow: 'auto' }}>
          <ErrorBoundary>
            <Routes routes={routes} fallback={<NotFound />} />
          </ErrorBoundary>
        </div>
      </RouterProvider>
    </NotificationProvider>
  );
}
