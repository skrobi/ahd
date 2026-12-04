/** Wskaźnik ładowania; inline – w wierszu tekstu (np. „Odświeżanie…” w pasku narzędzi). */
export function LoadingIndicator({ label = 'Ładowanie…', inline = false }: { label?: string; inline?: boolean }) {
  return (
    <div className={`ui-loading${inline ? ' ui-loading--inline' : ''}`} role="status" aria-live="polite">
      <span className="ui-spinner" aria-hidden="true" />
      <span>{label}</span>
    </div>
  );
}

/** Pasek postępu: value 0–1; brak value – postęp nieokreślony. */
export function ProgressBar({ value, label }: { value?: number; label: string }) {
  const determinate = value !== undefined;
  const percent = determinate ? Math.round(Math.min(1, Math.max(0, value)) * 100) : undefined;
  return (
    <div
      className={`ui-progress${determinate ? '' : ' ui-progress--indeterminate'}`}
      role="progressbar"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={percent}
    >
      <div className="ui-progress__bar" style={determinate ? { width: `${percent}%` } : undefined} />
    </div>
  );
}
