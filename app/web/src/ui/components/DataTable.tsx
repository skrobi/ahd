import type { ReactNode } from 'react';
import { Icon } from '../icons';
import type { SortState, SortValue } from '../table';

export type Column<T> = {
  key: string;
  header: string;
  /** Treść komórki; domyślnie wartość sortowania. */
  render?: (row: T) => ReactNode;
  /** Wartość do sortowania; brak – kolumna bez sortowania. */
  sortValue?: (row: T) => SortValue;
  align?: 'left' | 'right' | 'center';
  width?: string;
  /** Zawijanie długiego tekstu (np. komunikat błędu, nazwa pliku); domyślnie jedna linia. */
  wrap?: boolean;
};

type Props<T> = {
  columns: Column<T>[];
  rows: T[];
  rowKey: (row: T) => string | number;
  sort?: SortState;
  onSortChange?: (sort: SortState) => void;
  selectedKey?: string | number | null;
  onRowClick?: (row: T) => void;
  /** Zawartość, gdy brak wierszy (EmptyState). */
  empty?: ReactNode;
  label: string;
};

/**
 * Tabela danych: nagłówek przyklejony, sortowanie po kliknięciu nagłówka (rosnąco → malejąco → bez), wiersz
 * aktywny klawiaturą (Enter) i myszą. Przewija się tylko ta tabela – bez zagnieżdżonych tabel i suwaków.
 * Sortowanie, wyszukiwanie i strony liczy ekran (src/ui/table.ts).
 */
export function DataTable<T>({ columns, rows, rowKey, sort, onSortChange, selectedKey, onRowClick, empty, label }: Props<T>) {
  const nextSort = (key: string): SortState => {
    if (sort?.key !== key) return { key, direction: 'asc' };
    return sort.direction === 'asc' ? { key, direction: 'desc' } : null;
  };
  return (
    <div className="ui-table-wrap">
      <table className="ui-table" aria-label={label}>
        <thead>
          <tr>
            {columns.map((column) => {
              const sorted = sort?.key === column.key ? sort.direction : undefined;
              const className = column.align === 'right' ? 'num' : undefined;
              return (
                <th
                  key={column.key}
                  className={className}
                  style={{ width: column.width, textAlign: column.align }}
                  aria-sort={sorted === 'asc' ? 'ascending' : sorted === 'desc' ? 'descending' : undefined}
                >
                  {column.sortValue && onSortChange ? (
                    <button type="button" onClick={() => onSortChange(nextSort(column.key))}>
                      {column.header}
                      <Icon name={sorted === 'asc' ? 'up' : sorted === 'desc' ? 'down' : 'sort'} className="ui-icon ui-table__sort" />
                    </button>
                  ) : (
                    <span>{column.header}</span>
                  )}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const key = rowKey(row);
            const classes = [onRowClick && 'is-clickable', key === selectedKey && 'is-selected'].filter(Boolean).join(' ') || undefined;
            return (
              <tr
                key={key}
                className={classes}
                tabIndex={onRowClick ? 0 : undefined}
                aria-selected={onRowClick ? key === selectedKey : undefined}
                onClick={onRowClick ? () => onRowClick(row) : undefined}
                onKeyDown={
                  onRowClick
                    ? (event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          onRowClick(row);
                        }
                      }
                    : undefined
                }
              >
                {columns.map((column) => (
                  <td
                    key={column.key}
                    className={[column.align === 'right' && 'num', column.wrap && 'wrap'].filter(Boolean).join(' ') || undefined}
                    style={{ textAlign: column.align }}
                  >
                    {column.render ? column.render(row) : formatValue(column.sortValue?.(row))}
                  </td>
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>
      {rows.length === 0 && empty}
    </div>
  );
}

function formatValue(value: SortValue): ReactNode {
  if (value === null || value === undefined) return '–';
  if (value instanceof Date) return value.toLocaleString('pl-PL');
  if (typeof value === 'number') return value.toLocaleString('pl-PL');
  return String(value);
}
