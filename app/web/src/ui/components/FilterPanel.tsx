import { Button } from './Button';

export type FilterOption = { value: string; label: string; count?: number };
export type FilterGroup = { key: string; label: string; options: FilterOption[] };
export type FilterValue = Record<string, string[]>;

type Props = { groups: FilterGroup[]; value: FilterValue; onChange: (value: FilterValue) => void };

/** Filtry jako przełączane etykiety z licznikami: w grupie – dowolne z zaznaczonych, między grupami – wszystkie. */
export function FilterPanel({ groups, value, onChange }: Props) {
  const active = Object.values(value).some((values) => values.length > 0);
  const toggle = (group: string, option: string) => {
    const current = value[group] ?? [];
    const next = current.includes(option) ? current.filter((v) => v !== option) : [...current, option];
    onChange({ ...value, [group]: next });
  };
  return (
    <div className="ui-filters">
      {groups.map((group) => (
        <div key={group.key} className="ui-filter" role="group" aria-label={group.label}>
          <span className="ui-filter__label">{group.label}:</span>
          {group.options.map((option) => (
            <button
              key={option.value}
              type="button"
              className="ui-chip"
              aria-pressed={(value[group.key] ?? []).includes(option.value)}
              onClick={() => toggle(group.key, option.value)}
            >
              {option.label}
              {option.count !== undefined && <span className="ui-chip__count">{option.count}</span>}
            </button>
          ))}
        </div>
      ))}
      {active && (
        <Button variant="ghost" size="sm" icon="x" onClick={() => onChange({})}>
          Wyczyść filtry
        </Button>
      )}
    </div>
  );
}
