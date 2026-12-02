import { buildHref } from '../../router/match';
import { Icon, type IconName } from '../icons';

export type SidebarItem = { key: string; label: string; to: string; icon?: IconName; badge?: string | number };

/** Menu widoków ekranu (podtrasy) – menu modułów aplikacji pozostaje w powłoce WPF. */
export function Sidebar({ items, active, label }: { items: SidebarItem[]; active: string; label: string }) {
  return (
    <nav className="ui-sidebar" aria-label={label}>
      {items.map((item) => (
        <a key={item.key} className="ui-sidebar__item" href={buildHref(item.to)} aria-current={item.key === active ? 'page' : undefined}>
          {item.icon && <Icon name={item.icon} />}
          <span>{item.label}</span>
          {item.badge !== undefined && <span className="ui-sidebar__badge">{item.badge}</span>}
        </a>
      ))}
    </nav>
  );
}
