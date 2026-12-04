import { useEffect, useRef } from 'react';
import { Icon } from '../icons';

type Props = {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  label?: string;
  /** Skrót „/” ustawia kursor w polu (jedno pole na ekranie). */
  shortcut?: boolean;
};

/** Pole wyszukiwania z wyczyszczeniem (Esc albo ×). */
export function SearchInput({ value, onChange, placeholder = 'Szukaj…', label = 'Szukaj', shortcut = false }: Props) {
  const ref = useRef<HTMLInputElement>(null);
  useEffect(() => {
    if (!shortcut) return;
    const onKey = (event: KeyboardEvent) => {
      const target = event.target as HTMLElement;
      if (event.key === '/' && !['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName)) {
        event.preventDefault();
        ref.current?.focus();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [shortcut]);

  return (
    <div className="ui-search" role="search">
      <Icon name="search" />
      <input
        ref={ref}
        className="ui-input"
        type="search"
        value={value}
        placeholder={placeholder}
        aria-label={label}
        onChange={(event) => onChange(event.target.value)}
        onKeyDown={(event) => {
          if (event.key === 'Escape' && value) {
            event.stopPropagation();
            onChange('');
          }
        }}
      />
      {value && (
        <button type="button" className="ui-search__clear" aria-label="Wyczyść wyszukiwanie" onClick={() => onChange('')}>
          <Icon name="x" />
        </button>
      )}
    </div>
  );
}
