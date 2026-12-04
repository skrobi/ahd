import { describe, expect, it } from 'vitest';
import { buildHref, matchPath, parseHash } from './match';

describe('matchPath', () => {
  it('dopasowuje ścieżkę stałą i parametry', () => {
    expect(matchPath('/import', '/import')).toEqual({});
    expect(matchPath('/import/history/:id', '/import/history/42')).toEqual({ id: '42' });
    expect(matchPath('/import/history/:id', '/import/history/a%20b')).toEqual({ id: 'a b' });
  });

  it('odrzuca inną liczbę segmentów albo inny tekst', () => {
    expect(matchPath('/import/:id', '/import')).toBeNull();
    expect(matchPath('/import', '/import/x')).toBeNull();
    expect(matchPath('/import', '/preview')).toBeNull();
  });

  it('obsługuje * na końcu i nadmiarowe ukośniki', () => {
    expect(matchPath('/import/*', '/import/history/1')).toEqual({});
    expect(matchPath('/import', '//import/')).toEqual({});
  });
});

describe('parseHash / buildHref', () => {
  it('rozdziela ścieżkę i zapytanie', () => {
    const { path, query } = parseHash('#/import/history?status=error&q=abc');
    expect(path).toBe('/import/history');
    expect(query.get('status')).toBe('error');
    expect(query.get('q')).toBe('abc');
    expect(parseHash('').path).toBe('/');
  });

  it('pomija puste wartości zapytania', () => {
    expect(buildHref('/import/history', { status: 'error', q: '', page: 2, x: null })).toBe('#/import/history?status=error&page=2');
    expect(buildHref('import')).toBe('#/import');
  });
});
