import type { ReactNode } from 'react';
import { Button } from './Button';

export type Field = { label: string; value: ReactNode };

type Props = {
  title: ReactNode;
  subtitle?: ReactNode;
  status?: ReactNode;
  actions?: ReactNode;
  onClose?: () => void;
  children?: ReactNode;
};

/** Panel szczegółów wybranego elementu (obok listy albo jako osobny widok). */
export function DetailPanel({ title, subtitle, status, actions, onClose, children }: Props) {
  return (
    <section className="ui-card ui-detail" aria-label={typeof title === 'string' ? title : undefined}>
      <div className="ui-detail__header">
        <div className="ui-grow">
          <div className="ui-row">
            <h2 className="ui-detail__title">{title}</h2>
            {status}
          </div>
          {subtitle && <div className="muted">{subtitle}</div>}
        </div>
        {actions}
        {onClose && <Button variant="ghost" icon="x" aria-label="Zamknij szczegóły" onClick={onClose} />}
      </div>
      <div className="ui-detail__body">{children}</div>
    </section>
  );
}

/** Pola „etykieta – wartość” w siatce. */
export function Fields({ fields }: { fields: Field[] }) {
  return (
    <dl className="ui-fields">
      {fields.map((field) => (
        <div key={field.label}>
          <dt>{field.label}</dt>
          <dd>{field.value ?? '–'}</dd>
        </div>
      ))}
    </dl>
  );
}
