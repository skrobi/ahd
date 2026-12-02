import type { ReactNode } from 'react';
import { buildHref } from '../../router/match';
import { Icon } from '../icons';

type Props = {
  title: ReactNode;
  subtitle?: ReactNode;
  /** Powrót do widoku nadrzędnego (np. ze szczegółów importu do historii). */
  back?: { to: string; label: string };
  /** Status obok tytułu (StatusBadge). */
  status?: ReactNode;
  actions?: ReactNode;
};

/** Nagłówek ekranu: tytuł, opis, akcje po prawej – jak PageHeader ekranów WPF. */
export function PageHeader({ title, subtitle, back, status, actions }: Props) {
  return (
    <header className="ui-page-header">
      <div className="ui-page-header__text">
        {back && (
          <a className="ui-page-header__back" href={buildHref(back.to)}>
            <Icon name="back" />
            {back.label}
          </a>
        )}
        <h1>
          {title}
          {status}
        </h1>
        {subtitle && <p>{subtitle}</p>}
      </div>
      {actions && <div className="ui-page-header__actions">{actions}</div>}
    </header>
  );
}
