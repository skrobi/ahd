import { buildHref } from '../../router/match';
import { Icon, type IconName } from '../icons';

/** to – podtrasa; onSelect – akcja zamiast przejścia (np. otwarcie dotychczasowego ekranu WPF, external – znacznik ↗). */
export type SidebarItem = { key: string; label: string; to?: string; onSelect?: () => void; external?: boolean; title?: string; icon?: IconName; badge?: string | number };

/**
 * Menu widoków ekranu (podtrasy) – menu modułów aplikacji pozostaje w powłoce WPF. horizontal – zakładki nad treścią
 * (mało widoków, treść potrzebuje szerokości), domyślnie – kolumna po lewej.
 */
export function Sidebar({ items, active, label, horizontal = false }: { items: SidebarItem[]; active: string; label: string; horizontal?: boolean }) {
  return (
    <nav className={`ui-sidebar${horizontal ? ' ui-sidebar--tabs' : ''}`} aria-label={label}>
      {items.map((item) => {
        const content = (
          <>
            {item.icon && <Icon name={item.icon} />}
            <span>{item.label}</span>
            {item.external && <Icon name="external" className="ui-icon ui-sidebar__external" />}
            {item.badge !== undefined && <span className="ui-sidebar__badge">{item.badge}</span>}
          </>
        );
        return item.onSelect ? (
          <button key={item.key} type="button" className="ui-sidebar__item" title={item.title} onClick={item.onSelect}>
            {content}
          </button>
        ) : (
          <a key={item.key} className="ui-sidebar__item" href={buildHref(item.to ?? '/')} title={item.title} aria-current={item.key === active ? 'page' : undefined}>
            {content}
          </a>
        );
      })}
    </nav>
  );
}
