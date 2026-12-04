import { createContext, useContext, useEffect, useMemo, useState, type AnchorHTMLAttributes, type ReactNode } from 'react';
import { buildHref, matchPath, parseHash } from './match';

/**
 * Nawigacja wewnątrz ekranu webowego: adres w części „#” (bez serwera HTTP – zasoby z exe). Ekran modułu ma trasę
 * główną (np. #/import), widoki ekranu – podtrasy (#/import/history/42). Przejście do innego modułu – powłoka
 * webowa (shell/modules.ts, openModule): ten sam router, adres pierwszego członu = trasa modułu.
 */
export type Route = { pattern: string; render: (params: Record<string, string>) => ReactNode };

type Location = { path: string; query: URLSearchParams };

const LocationContext = createContext<Location>({ path: '/', query: new URLSearchParams() });

export function RouterProvider({ children }: { children: ReactNode }) {
  const [hash, setHash] = useState(() => window.location.hash);
  useEffect(() => {
    const onChange = () => setHash(window.location.hash);
    window.addEventListener('hashchange', onChange);
    return () => window.removeEventListener('hashchange', onChange);
  }, []);
  const location = useMemo(() => parseHash(hash), [hash]);
  return <LocationContext.Provider value={location}>{children}</LocationContext.Provider>;
}

export function useLocation(): Location {
  return useContext(LocationContext);
}

/** Pierwsza pasująca trasa; brak – fallback. */
export function Routes({ routes, fallback }: { routes: Route[]; fallback: ReactNode }) {
  const { path } = useLocation();
  for (const route of routes) {
    const params = matchPath(route.pattern, path);
    if (params) return <>{route.render(params)}</>;
  }
  return <>{fallback}</>;
}

/** Przejście (replace – bez wpisu w historii, np. zmiana filtra). */
export function navigate(path: string, query?: Record<string, string | number | null | undefined>, replace = false): void {
  const href = buildHref(path, query);
  if (replace) window.history.replaceState(null, '', href);
  else window.location.hash = href;
  if (replace) window.dispatchEvent(new HashChangeEvent('hashchange'));
}

export function Link({ to, children, ...rest }: { to: string } & AnchorHTMLAttributes<HTMLAnchorElement>) {
  return (
    <a href={buildHref(to)} {...rest}>
      {children}
    </a>
  );
}
