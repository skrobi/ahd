import type { ButtonHTMLAttributes } from 'react';
import { Icon, type IconName } from '../icons';

type Props = ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: 'primary' | 'secondary' | 'danger' | 'ghost';
  size?: 'md' | 'sm';
  icon?: IconName;
  /** Operacja trwa – przycisk nieaktywny ze wskaźnikiem. */
  busy?: boolean;
};

export function Button({ variant = 'secondary', size = 'md', icon, busy, children, className, disabled, type = 'button', ...rest }: Props) {
  const classes = ['ui-btn', `ui-btn--${variant}`, size === 'sm' && 'ui-btn--sm', !children && 'ui-btn--icon', className].filter(Boolean).join(' ');
  return (
    <button type={type} className={classes} disabled={disabled || busy} aria-busy={busy || undefined} {...rest}>
      {busy ? <span className="ui-spinner" style={{ width: 14, height: 14 }} aria-hidden="true" /> : icon && <Icon name={icon} />}
      {children}
    </button>
  );
}
