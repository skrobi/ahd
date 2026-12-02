import type { ReactNode } from 'react';
import { Icon, type IconName } from '../icons';

/** Pusty stan: co się stało i co można zrobić (np. „Brak importów spełniających filtry” + „Wyczyść filtry”). */
export function EmptyState({ title, description, icon = 'inbox', action }: { title: string; description?: ReactNode; icon?: IconName; action?: ReactNode }) {
  return (
    <div className="ui-empty">
      <Icon name={icon} />
      <div className="ui-empty__title">{title}</div>
      {description && <p>{description}</p>}
      {action}
    </div>
  );
}
