export type Tone = 'ok' | 'warning' | 'error' | 'info' | 'running' | 'stale' | 'neutral';

/** Status słowem i kolorem (nigdy sam kolor) – kolory jak pigułka statusu WPF. */
export function StatusBadge({ tone, label, title }: { tone: Tone; label: string; title?: string }) {
  return (
    <span className={`ui-badge ui-badge--${tone}`} title={title}>
      <span className="ui-badge__dot" aria-hidden="true" />
      {label}
    </span>
  );
}
