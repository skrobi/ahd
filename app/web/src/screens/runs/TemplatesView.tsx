import { useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { RunTemplateView, RunTemplatesView } from '../../bridge/contracts/runTemplates';
import { Button, DataTable, StatusBadge, type Column } from '../../ui/components';
import { ConfirmDelete, RowActions, SaveMessage, useConfigAction, useDone, yesNo } from '../administration/SaveMessage';
import { TemplateEditor, type TemplateDraft } from './TemplateEditor';
import { nextName } from './steps';

/** Lista szablonów przebiegów: nowy, zmiana, kopia (nazwa „… – kopia”, nieaktywna) i usunięcie w osobnych oknach. */
export function TemplatesView({ data, reload }: { data: RunTemplatesView; reload: () => void }) {
  const [editing, setEditing] = useState<TemplateDraft | null>(null);
  const [deleting, setDeleting] = useState<RunTemplateView | null>(null);
  const after = useDone(reload);
  const starters = useConfigAction(after.done);
  const names = data.templates.map((t) => t.code);

  const draft = (source: RunTemplateView | null, isNew: boolean): TemplateDraft => ({
    isNew,
    id: isNew ? null : (source!.id ?? null),
    code: isNew ? nextName(source ? `${source.code} – kopia` : 'Nowy przebieg', names) : source!.code,
    projectType: source?.projectType ?? data.projectTypes[0] ?? 'Wszystkie',
    isActive: isNew ? false : source!.isActive,
    description: source?.description ?? '',
    steps: source?.steps ?? data.newTemplateSteps,
    programs: isNew ? [] : source!.programs,
  });

  const columns: Column<RunTemplateView>[] = [
    { key: 'code', header: 'Nazwa', sortValue: (t) => t.code, render: (t) => <strong>{t.code}</strong> },
    { key: 'type', header: 'Domyślny dla typu', sortValue: (t) => t.projectType, render: (t) => t.projectType },
    { key: 'active', header: 'Aktywny', render: (t) => (t.isActive ? yesNo(true) : <StatusBadge tone="neutral" label="nieaktywny" />) },
    { key: 'steps', header: 'Etapy', wrap: true, render: (t) => <span className="runs-steps">{t.steps.map((s) => s.name).join(' → ')}</span> },
    { key: 'programs', header: 'Programy', wrap: true, render: (t) => (t.programs.length ? t.programs.join(', ') : '–') },
    {
      key: 'actions', header: '', align: 'right', render: (t) => (
        <RowActions>
          <Button size="sm" variant="ghost" onClick={() => setEditing(draft(t, false))}>Zmień</Button>
          <Button size="sm" variant="ghost" title="Nowy szablon z etapami tego (nieaktywny)" onClick={() => setEditing(draft(t, true))}>Kopiuj</Button>
          <Button size="sm" variant="ghost" title="Usuwa szablon (historia zostaje); szablonu wybranego w programach nie można usunąć" onClick={() => setDeleting(t)}>Usuń</Button>
        </RowActions>
      ),
    },
  ];

  return (
    <section className="ui-card">
      <div className="adm__head">
        <h2>Szablony przebiegów</h2>
        <span className="ui-grow" />
        <Button icon="refresh" variant="ghost" size="sm" onClick={reload}>Odśwież</Button>
        {data.missingStarters && (
          <Button busy={starters.busy} title="Wewnętrzny (domyślny dla wszystkich typów, także SAC) i CAS (domyślny dla CAS) – etapy jak w definicji wbudowanej"
            onClick={() => void starters.run(() => bridge().call('RunTemplates.CreateStarters', undefined))}>
            Utwórz szablony startowe
          </Button>
        )}
        <Button variant="primary" onClick={() => setEditing(draft(null, true))}>Nowy szablon</Button>
      </div>
      <p className="muted runs-hint">Program bez wybranego przebiegu dostaje aktywny szablon swojego typu, a bez niego – szablon „Wszystkie”. Tylko aktywny szablon można wybrać w programie i uruchomić.</p>
      <SaveMessage result={starters.result ?? after.message} />
      <DataTable columns={columns} rows={data.templates} rowKey={(t) => t.code} label="Szablony przebiegów"
        onRowClick={(t) => setEditing(draft(t, false))}
        empty={<p className="muted">Brak szablonów – programy używają definicji wbudowanej.</p>} />
      {editing && (
        <TemplateEditor key={editing.code} draft={editing} data={data} onClose={() => setEditing(null)}
          onDone={(r) => {
            setEditing(null);
            after.done(r);
          }} />
      )}
      {deleting && (
        <ConfirmDelete title={`Usunąć szablon „${deleting.code}”?`} onClose={() => setDeleting(null)}
          onConfirm={() => bridge().call('RunTemplates.Delete', { code: deleting.code })}
          onDone={(r) => {
            setDeleting(null);
            after.done(r);
          }}>
          <p>Szablon zniknie z listy; historia zostaje.</p>
          {deleting.programs.length > 0 && <p className="runs-warn">Szablon jest wybrany w programach: {deleting.programs.join(', ')} – nie można go usunąć, dopóki programy go wskazują.</p>}
        </ConfirmDelete>
      )}
    </section>
  );
}
