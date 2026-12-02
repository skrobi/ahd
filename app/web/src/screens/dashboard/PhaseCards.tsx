import { bridge } from '../../bridge/bridge';
import type { DashboardCard } from '../../bridge/contracts/dashboard';
import { StatusBadge, useNotify } from '../../ui/components';
import { Icon } from '../../ui/icons';
import { badgeTone } from './dashboard';

const toneLabel = { error: 'Wymaga działania', warning: 'Do sprawdzenia', ok: 'W porządku', info: 'W toku', neutral: 'Brak danych' } as const;

/** Karty faz globalnych: stan jednym słowem i kolorem, szczegóły w etykietach; klik – ekran modułu. */
export function PhaseCards({ cards }: { cards: DashboardCard[] }) {
  const { notifyError } = useNotify();
  const open = (key: string) => bridge().call('Shell.Navigate', { moduleKey: key }).catch((error) => notifyError('Przejście nie powiodło się', error));

  return (
    <div className="dashboard__cards">
      {cards.map((card) => {
        const content = (
          <>
            <div className="phase-card__top">
              <span className="phase-card__title">{card.code}</span>
              <span className="phase-card__tag">{card.tag}</span>
            </div>
            <StatusBadge tone={badgeTone(card.tone)} label={toneLabel[card.tone]} />
            <div className="phase-card__subtitle">{card.subtitle}</div>
            <div className="phase-card__pills">
              {card.pills.map((pill) => (
                <StatusBadge key={pill.text} tone={badgeTone(pill.tone)} label={pill.text} />
              ))}
            </div>
            {card.moduleKey && (
              <span className="phase-card__go">
                Otwórz <Icon name="next" />
              </span>
            )}
          </>
        );
        const className = `ui-card phase-card phase-card--${card.tone}`;
        return card.moduleKey ? (
          <button key={card.code} type="button" className={`${className} phase-card--link`} onClick={() => open(card.moduleKey!)}>
            {content}
          </button>
        ) : (
          <div key={card.code} className={className}>
            {content}
          </div>
        );
      })}
    </div>
  );
}
