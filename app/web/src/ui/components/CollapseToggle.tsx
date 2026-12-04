import { Icon } from '../icons';

type Props = { collapsed: boolean; onToggle: () => void; label: string; controls?: string };

/** Przycisk zwijania panelu (strzałka): stan dla czytnika ekranu (aria-expanded), podpowiedź „Zwiń / Rozwiń …”. */
export function CollapseToggle({ collapsed, onToggle, label, controls }: Props) {
  const title = `${collapsed ? 'Rozwiń' : 'Zwiń'}: ${label}`;
  return (
    <button type="button" className="ui-collapse" aria-expanded={!collapsed} aria-controls={controls} aria-label={title} title={title} onClick={onToggle}>
      <Icon name={collapsed ? 'next' : 'down'} />
    </button>
  );
}
