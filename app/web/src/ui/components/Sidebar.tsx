import { buildHref } from '../../router/match';
import { Icon, type IconName } from '../icons';

export type SidebarItem = { key: string; label: string; to: string; icon?: IconName; badge?: string | number };

/**
 * Menu widoków ekranu (podtrasy) – menu modułów aplikacji pozostaje w powłoce WPF. horizontal – zakładki nad treścią
 * (mało widoków, treść potrzebuje szerokości), domyślnie – kolumna po lewej.
 */
export function Sidebar({ items, active, label, horizontal = false }: { items: SidebarItem[]; active: string; label: string; horizontal?: boolean }) {
  return (
    <nav className={`ui-sidebar${horizontal ? ' ui-sidebar--tabs' : ''}`} aria-label={label}>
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
