import { useState } from 'react';
import { Alert, Button, LoadingIndicator, Modal, ProgressBar, StatusBadge, useNotify } from '../../ui/components';

export function ComponentsView() {
  const { notify } = useNotify();
  const [modal, setModal] = useState(false);
  return (
    <div className="ui-stack">
      <section className="ui-card ui-card__body">
        <h2>Przyciski, statusy, powiadomienia</h2>
        <div className="ui-row" style={{ marginBottom: 12 }}>
          <Button variant="primary" icon="play">Akcja główna</Button>
          <Button icon="refresh">Odśwież</Button>
          <Button variant="danger" icon="stop">Anuluj</Button>
          <Button variant="ghost">Pomocniczy</Button>
          <Button busy>Trwa…</Button>
          <Button disabled>Niedostępny</Button>
          <Button onClick={() => setModal(true)}>Okno modalne</Button>
        </div>
        <div className="ui-row" style={{ marginBottom: 12 }}>
          <StatusBadge tone="ok" label="Zakończony" />
          <StatusBadge tone="warning" label="Ostrzeżenia" />
          <StatusBadge tone="error" label="Błąd" />
          <StatusBadge tone="running" label="Trwa" />
          <StatusBadge tone="info" label="Nowy plik" />
          <StatusBadge tone="stale" label="Nieaktualny" />
          <StatusBadge tone="neutral" label="Pominięty" />
        </div>
        <div className="ui-row" style={{ marginBottom: 12 }}>
          <Button size="sm" onClick={() => notify({ tone: 'ok', title: 'Zapisano', message: 'Powiadomienie znika po 5 s.' })}>Powiadomienie OK</Button>
          <Button size="sm" onClick={() => notify({ tone: 'warning', title: 'Uwaga', message: '3 pliki pominięte.' })}>Ostrzeżenie</Button>
          <Button size="sm" onClick={() => notify({ tone: 'error', title: 'Błąd importu', message: 'Błędy zostają do zamknięcia.' })}>Błąd</Button>
          <LoadingIndicator inline label="Wskaźnik w wierszu" />
          <div style={{ width: 160 }}>
            <ProgressBar value={0.62} label="Postęp przykładowy" />
          </div>
          <div style={{ width: 160 }}>
            <ProgressBar label="Postęp nieokreślony" />
          </div>
        </div>
        <Alert tone="info" title="Komunikat w treści">
          Stały komunikat na ekranie – np. „Źródło nie zostało sprawdzone od 3 dni”.
        </Alert>
      </section>

      <Modal
        open={modal}
        title="Okno modalne"
        onClose={() => setModal(false)}
        footer={
          <>
            <Button onClick={() => setModal(false)}>Anuluj</Button>
            <Button variant="primary" onClick={() => { setModal(false); notify({ tone: 'ok', title: 'Potwierdzono' }); }}>
              Potwierdź
            </Button>
          </>
        }
      >
        Okno zamyka Esc, kliknięcie tła albo ×. Fokus pozostaje w oknie (Tab), po zamknięciu wraca na przycisk.
      </Modal>
    </div>
  );
}
