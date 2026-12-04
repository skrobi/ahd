/** Dopasowanie ścieżki do wzorca „/import/history/:id” – parametry jako tekst; null – brak dopasowania. */
export function matchPath(pattern: string, path: string): Record<string, string> | null {
  const patternParts = split(pattern);
  const pathParts = split(path);
  const wildcard = patternParts[patternParts.length - 1] === '*';
  if (wildcard) patternParts.pop();
  if (wildcard ? pathParts.length < patternParts.length : pathParts.length !== patternParts.length) return null;
  const params: Record<string, string> = {};
  for (let i = 0; i < patternParts.length; i++) {
    const expected = patternParts[i]!;
    const actual = pathParts[i]!;
    if (expected.startsWith(':')) params[expected.slice(1)] = decodeURIComponent(actual);
    else if (expected !== actual) return null;
  }
  return params;
}

/** Hash adresu → ścieżka i zapytanie: „#/import/history?status=error” → { path: '/import/history', query }. */
export function parseHash(hash: string): { path: string; query: URLSearchParams } {
  const raw = hash.replace(/^#/, '') || '/';
  const [path = '/', search = ''] = raw.split('?');
  return { path: normalize(path), query: new URLSearchParams(search) };
}

/** Adres z ścieżki i zapytania (puste wartości pomijane). */
export function buildHref(path: string, query?: Record<string, string | number | null | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined && value !== '') params.set(key, String(value));
  }
  const search = params.toString();
  return `#${normalize(path)}${search ? `?${search}` : ''}`;
}

function normalize(path: string): string {
  return '/' + split(path).join('/');
}

function split(path: string): string[] {
  return path.split('/').filter((part) => part.length > 0);
}
