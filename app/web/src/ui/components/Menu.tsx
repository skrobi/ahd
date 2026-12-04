import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { Icon, type IconName } from '../icons';
import { Button } from './Button';

/** Pozycja menu: polecenie (z opcjonalnym skrótem i podmenu) albo separator. */
export type MenuItem =
  | { separator: true }
  | {
      separator?: false;
      label: string;
      icon?: IconName;
      shortcut?: string;
      disabled?: boolean;
      /** Powód niedostępności – podpowiedź pozycji. */
      hint?: string;
      danger?: boolean;
      onSelect?: () => void;
      items?: MenuItem[];
    };

type Command = Exclude<MenuItem, { separator: true }>;
const isCommand = (i: MenuItem): i is Command => !i.separator;

/**
 * Menu poleceń w warstwie nad ekranem (menu kontekstowe PPM, menu przycisku): klawiatura – ↑/↓, Enter, → / ← (podmenu),
 * Esc; klik poza menu zamyka. Położenie dopasowane do okna.
 */
export function Menu({ items, x, y, onClose, label }: { items: MenuItem[]; x: number; y: number; onClose: () => void; label: string }) {
  const ref = useRef<HTMLUListElement>(null);
  const [at, setAt] = useState({ left: x, top: y });
  const [hi, setHi] = useState(() => items.findIndex((i) => isCommand(i) && !i.disabled));
  const [open, setOpen] = useState<number | null>(null);

  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    const r = el.getBoundingClientRect();
    setAt({ left: Math.max(4, Math.min(x, window.innerWidth - r.width - 4)), top: Math.max(4, Math.min(y, window.innerHeight - r.height - 4)) });
    el.focus();
  }, [x, y]);

  useEffect(() => {
    const away = (e: PointerEvent) => {
      if (!(e.target as HTMLElement).closest('.ui-menu')) onClose();
    };
    const blur = () => onClose();
    window.addEventListener('pointerdown', away, true);
    window.addEventListener('blur', blur);
    window.addEventListener('resize', blur);
    return () => {
      window.removeEventListener('pointerdown', away, true);
      window.removeEventListener('blur', blur);
      window.removeEventListener('resize', blur);
    };
  }, [onClose]);

  const step = (d: 1 | -1) => {
    for (let i = 1; i <= items.length; i++) {
      const n = (hi + d * i + items.length) % items.length;
      const item = items[n]!;
      if (isCommand(item) && !item.disabled) return setHi(n);
    }
  };
  const run = (item: Command, index: number) => {
    if (item.disabled) return;
    if (item.items) return setOpen(index);
    onClose();
    item.onSelect?.();
  };

  return createPortal(
    <ul
      ref={ref}
      className="ui-menu"
      role="menu"
      aria-label={label}
      tabIndex={-1}
      style={{ left: at.left, top: at.top }}
      onContextMenu={(e) => e.preventDefault()}
      onKeyDown={(e) => {
        e.stopPropagation();
        const item = items[hi];
        if (e.key === 'ArrowDown') (e.preventDefault(), step(1));
        else if (e.key === 'ArrowUp') (e.preventDefault(), step(-1));
        else if (e.key === 'Escape' || (e.key === 'ArrowLeft' && open === null)) (e.preventDefault(), onClose());
        else if ((e.key === 'Enter' || e.key === ' ' || e.key === 'ArrowRight') && item && isCommand(item)) (e.preventDefault(), run(item, hi));
      }}
    >
      {items.map((item, index) =>
        !isCommand(item) ? (
          <li key={`s${index}`} className="ui-menu__sep" role="separator" />
        ) : (
          <li
            key={item.label}
            role="menuitem"
            aria-disabled={item.disabled || undefined}
            aria-haspopup={item.items ? 'menu' : undefined}
            className={['ui-menu__item', hi === index && 'is-hi', item.danger && 'is-danger', item.disabled && 'is-disabled'].filter(Boolean).join(' ')}
            title={item.disabled ? item.hint : undefined}
            onPointerEnter={() => {
              setHi(index);
              setOpen(item.items && !item.disabled ? index : null);
            }}
            onClick={() => run(item, index)}
          >
            <span className="ui-menu__icon">{item.icon && <Icon name={item.icon} />}</span>
            <span className="ui-menu__label">{item.label}</span>
            {item.shortcut && <kbd className="ui-menu__kbd">{item.shortcut}</kbd>}
            {item.items && <Icon name="next" />}
            {item.items && open === index && (
              <SubMenu items={item.items} parent={ref} index={index} onClose={onClose} label={item.label} />
            )}
          </li>
        ),
      )}
    </ul>,
    document.body,
  );
}

function SubMenu({ items, parent, index, onClose, label }: { items: MenuItem[]; parent: React.RefObject<HTMLUListElement | null>; index: number; onClose: () => void; label: string }) {
  const li = parent.current?.children[index]?.getBoundingClientRect();
  if (!li) return null;
  return <Menu items={items} x={li.right - 2} y={li.top - 4} onClose={onClose} label={label} />;
}

/** Przycisk z menu poleceń (np. „Dodaj ▾”). */
export function MenuButton({ label, icon, items, title, children }: { label: string; icon?: IconName; items: MenuItem[]; title?: string; children?: ReactNode }) {
  const [at, setAt] = useState<{ x: number; y: number } | null>(null);
  const ref = useRef<HTMLSpanElement>(null);
  return (
    <span ref={ref} className="ui-menu-button">
      <Button
        size="sm"
        icon={icon}
        title={title}
        aria-haspopup="menu"
        aria-expanded={at !== null}
        onClick={() => {
          if (at) return setAt(null);
          const r = ref.current!.getBoundingClientRect();
          setAt({ x: r.left, y: r.bottom + 2 });
        }}
      >
        {children ?? label} <Icon name="down" />
      </Button>
      {at && <Menu items={items} x={at.x} y={at.y} onClose={() => setAt(null)} label={label} />}
    </span>
  );
}
