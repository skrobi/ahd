import type { ReactNode } from 'react';
import { CollapseToggle } from '../../ui/components';
import { Icon } from '../../ui/icons';

type Props = {
  id: string;
  title: string;
  /** Liczniki obok tytułu – widoczne także po zwinięciu. */
  badges?: ReactNode;
  /** Opis obok tytułu – tylko rozwinięty panel. */
  note?: ReactNode;
  collapsed: boolean;
  onToggle: () => void;
  grow?: number;
  children: ReactNode;
};

/**
 * Panel Pulpitu z zwijaniem: zwinięty – wąski pasek z tytułem i licznikami (obok drugiego panelu) albo sam nagłówek
 * (panele jeden pod drugim); klik w pasek rozwija. Stan zapamiętuje ekran (ustawienie użytkownika).
 */
export function DashboardPanel({ id, title, badges, note, collapsed, onToggle, grow = 1, children }: Props) {
  if (collapsed) {
    return (
      <section className="ui-card dashboard-panel dashboard-panel--collapsed" aria-labelledby={`${id}-title`}>
        <button type="button" className="dashboard-panel__strip" onClick={onToggle} aria-expanded={false} aria-controls={`${id}-body`} aria-label={`Rozwiń: ${title}`} title={`Rozwiń: ${title}`}>
          <Icon name="next" />
          <h2 id={`${id}-title`}>{title}</h2>
          <span className="dashboard-panel__badges">{badges}</span>
        </button>
      </section>
    );
  }
  return (
    <section className="ui-card dashboard-panel" style={{ flexGrow: grow }} aria-labelledby={`${id}-title`}>
      <header className="dashboard-panel__header">
        <CollapseToggle collapsed={false} onToggle={onToggle} label={title} controls={`${id}-body`} />
        <h2 id={`${id}-title`}>{title}</h2>
        {badges}
        {note}
      </header>
      <div id={`${id}-body`} className="dashboard-panel__content">
        {children}
      </div>
    </section>
  );
}

