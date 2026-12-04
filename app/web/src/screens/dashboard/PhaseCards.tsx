import type { DashboardCard } from '../../bridge/contracts/dashboard';
import { CollapseToggle, StatusBadge, useNotify } from '../../ui/components';
import { Icon } from '../../ui/icons';
import { openModule } from '../../shell/modules';
import { badgeTone } from './dashboard';

const toneLabel = { error: 'Wymaga działania', warning: 'Do sprawdzenia', ok: 'W porządku', info: 'W toku', neutral: 'Brak danych' } as const;

/** Karty faz globalnych: stan jednym słowem i kolorem, szczegóły w etykietach; klik – ekran modułu. */
export function PhaseCards({ cards, collapsed, onToggle }: { cards: DashboardCard[]; collapsed: boolean; onToggle: () => void }) {
  const { notify } = useNotify();
  const open = (key: string) => {
    if (!openModule(key)) notify({ tone: 'warning', title: 'Przejście nie powiodło się', message: `Moduł ${key} nie ma ekranu w menu.` });
  };

  const header = (
    <div className="dashboard__section-header">
      <CollapseToggle collapsed={collapsed} onToggle={onToggle} label="Fazy globalne" controls="phase-cards" />
      <h2>Fazy globalne</h2>
    </div>
  );

  // Zwinięte – jeden wiersz skrótów: nazwa i stan karty, klik otwiera moduł.
  if (collapsed)
    return (
      <section className="dashboard__phases is-collapsed" aria-label="Fazy globalne">
        {header}
        <div className="phase-strip" id="phase-cards">
          {cards.map((card) => (
            <button
              key={card.code}
              type="button"
              className={`phase-strip__item phase-card--${card.tone}`}
              disabled={!card.moduleKey}
              onClick={() => card.moduleKey && open(card.moduleKey)}
              title={card.subtitle}
            >
              <span className="phase-strip__name">{card.code}</span>
              <StatusBadge tone={badgeTone(card.tone)} label={toneLabel[card.tone]} />
            </button>
          ))}
        </div>
      </section>
    );

  return (
    <section className="dashboard__phases" aria-label="Fazy globalne">
      {header}
    <div className="dashboard__cards" id="phase-cards">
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
    </section>
  );
}
