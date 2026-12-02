import type { ReactNode } from 'react';
import { Icon } from '../icons';

/** Komunikat w treści ekranu (stały, w odróżnieniu od powiadomienia). */
export function Alert({ tone, title, children, action }: { tone: 'ok' | 'info' | 'warning' | 'error'; title?: string; children?: ReactNode; action?: ReactNode }) {
  return (
    <div className={`ui-alert ui-alert--${tone}`} role={tone === 'error' ? 'alert' : 'status'}>
      <Icon name={tone === 'ok' ? 'check' : tone === 'info' ? 'info' : 'alert'} />
      <div className="ui-alert__text">
        {title && <div className="ui-alert__title">{title}</div>}
        {children}
      </div>
      {action}
    </div>
  );
}
