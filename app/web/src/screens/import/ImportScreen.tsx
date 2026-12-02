import { Sidebar, type SidebarItem } from '../../ui/components';
import { BatchDetailView } from './BatchDetailView';
import { HistoryView } from './HistoryView';
import { ImportHome } from './ImportHome';
import { useImportSession } from './useImportSession';
import './import.css';

export type ImportView = { kind: 'sources' } | { kind: 'history' } | { kind: 'batch'; batchId: number };

/**
 * Import RABIT (F05, G1) – ekran webowy modułu Import. Widoki (podtrasy): #/import – ostatni import, uruchomienie i postęp,
 * #/import/history – historia importów, #/import/history/:id – szczegóły importu. Stan importu wspólny dla widoków
 * (import trwa dalej przy przełączaniu widoku i modułu).
 */
export function ImportScreen({ view }: { view: ImportView }) {
  const session = useImportSession();
  const items: SidebarItem[] = [
    { key: 'sources', label: 'Import', to: '/import', icon: 'download', badge: session.busy === 'import' ? 'w toku' : undefined },
    { key: 'history', label: 'Historia importów', to: '/import/history', icon: 'history' },
  ];
  return (
    <div className="ui-page import">
      <Sidebar items={items} active={view.kind === 'sources' ? 'sources' : 'history'} label="Widoki importu" horizontal />
      <div className="import__body">
        <div className="import__main">
          {view.kind === 'sources' && <ImportHome session={session} />}
          {view.kind === 'history' && <HistoryView version={session.historyVersion} />}
          {view.kind === 'batch' && <BatchDetailView batchId={view.batchId} version={session.historyVersion} />}
        </div>
      </div>
    </div>
  );
}
