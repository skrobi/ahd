import { Button } from './Button';

type Props = { page: number; pageCount: number; total: number; from: number; to: number; onPage: (page: number) => void };

/** Stronicowanie: „1–25 z 137”, poprzednia / następna, numery stron z pominięciem środka. */
export function Pagination({ page, pageCount, total, from, to, onPage }: Props) {
  if (total === 0) return null;
  return (
    <nav className="ui-pagination" aria-label="Strony">
      <span>
        {from}–{to} z {total.toLocaleString('pl-PL')}
      </span>
      {pageCount > 1 && (
        <div className="ui-pagination__pages">
          <Button size="sm" icon="back" aria-label="Poprzednia strona" disabled={page <= 1} onClick={() => onPage(page - 1)} />
          {pageNumbers(page, pageCount).map((number, index) =>
            number === null ? (
              <span key={`gap-${index}`} style={{ alignSelf: 'center' }}>
                …
              </span>
            ) : (
              <Button key={number} size="sm" aria-current={number === page ? 'page' : undefined} onClick={() => onPage(number)}>
                {number}
              </Button>
            ),
          )}
          <Button size="sm" icon="next" aria-label="Następna strona" disabled={page >= pageCount} onClick={() => onPage(page + 1)} />
        </div>
      )}
    </nav>
  );
}

/** Numery stron: pierwsza, ostatnia, bieżąca ±1; null – przerwa. */
export function pageNumbers(page: number, pageCount: number): Array<number | null> {
  const wanted = new Set([1, pageCount, page - 1, page, page + 1].filter((n) => n >= 1 && n <= pageCount));
  const sorted = [...wanted].sort((a, b) => a - b);
  const result: Array<number | null> = [];
  sorted.forEach((n, i) => {
    if (i > 0 && n - sorted[i - 1]! > 1) result.push(null);
    result.push(n);
  });
  return result;
}
