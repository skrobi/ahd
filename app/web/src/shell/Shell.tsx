import { useEffect, useState, useSyncExternalStore, type ReactNode } from 'react';
import { bridge } from '../bridge/bridge';
import type { ShellMenu } from '../bridge/contracts/app';
import { ModuleKeys } from '../bridge/contracts/app';
import { loadUserSettings, userSettingsLoaded } from '../settings/userSettings';
import { Alert, Button, LoadingIndicator } from '../ui/components';
import { Icon, type IconName } from '../ui/icons';
import { activeModule, moduleOf, openModule, setModules, subscribeModule } from './modules';
import './shell.css';

const ICONS: Record<string, IconName> = {
  [ModuleKeys.dashboard]: 'grid',
  [ModuleKeys.import]: 'download',
  [ModuleKeys.projects]: 'folder',
  [ModuleKeys.cam]: 'history',
  [ModuleKeys.runs]: 'pulse',
  [ModuleKeys.masterData]: 'book',
  [ModuleKeys.administration]: 'settings',
  [ModuleKeys.diagnostics]: 'activity',
  [ModuleKeys.webPreview]: 'sparkle',
};

/**
 * Powłoka aplikacji (okno PZL-EV.exe): pasek środowiska, menu modułów (Shell.GetMenu – kolejność i etykiety z
 * Shell/ModuleCatalog.cs), stopka z wersją i bazą; w obszarze strony – ekran aktywnego modułu (children: trasy App.tsx).
 * Menu zwijane do ikon (więcej miejsca na tabelę struktury); moduł wraca do ostatniego widoku. Ustawienia widoku modułu
 * wczytywane przed pierwszym pokazaniem jego ekranu.
 */
export function Shell({ children }: { children: ReactNode }) {
  const [menu, setMenu] = useState<ShellMenu>();
  const [error, setError] = useState<string>();
  const [attempt, setAttempt] = useState(0);
  const [collapsed, setCollapsed] = useState(() => window.innerWidth < 720);
  const active = useSyncExternalStore(subscribeModule, activeModule);
  const [readyFor, setReadyFor] = useState<string>();

  useEffect(() => {
    let cancelled = false;
    setError(undefined);
    bridge()
      .call('Shell.GetMenu')
      .then((result) => {
        if (cancelled) return;
        setModules(result.modules);
        // Adres spoza modułów (np. pierwszy start) – ekran pierwszego modułu menu (Pulpit).
        if (!moduleOf(window.location.hash) && result.modules[0]) openModule(result.modules[0].key);
        setMenu(result);
      })
      .catch((e: unknown) => !cancelled && setError(e instanceof Error ? e.message : String(e)));
    return () => {
      cancelled = true;
    };
  }, [attempt]);

  useEffect(() => {
    if (!active) return;
    if (userSettingsLoaded()) setReadyFor(active);
    else void loadUserSettings().then(() => setReadyFor(active));
  }, [active]);

  return (
    <div className="shell">
      <header className="shell-envbar">
        <strong className="shell-brand">PZL-EV</strong>
        <span className="muted shell-tagline">Pipeline EV · PZL Mielec</span>
        <span className="shell-spacer" />
        {menu && <span className="shell-env">{menu.environment}</span>}
        {menu && (
          <span className="muted shell-user" title="Konto Windows (AD) bieżącego użytkownika">
            {menu.user}
          </span>
        )}
      </header>
      <div className="shell-main">
        <nav className={`shell-nav${collapsed ? ' is-collapsed' : ''}`} aria-label="Moduły">
          <button type="button" className="shell-nav__item" onClick={() => setCollapsed((c) => !c)} title="Zwiń / rozwiń menu" aria-label="Zwiń / rozwiń menu">
            <Icon name="menu" />
          </button>
          {menu?.modules.map((m) => (
            <button
              key={m.key}
              type="button"
              className="shell-nav__item"
              aria-current={m.key === active ? 'page' : undefined}
              title={m.label}
              onClick={() => openModule(m.key)}
            >
              <Icon name={ICONS[m.key] ?? 'layers'} />
              <span className="shell-nav__label">{m.label}</span>
              {m.badge && <span className="shell-nav__badge">{m.badge}</span>}
            </button>
          ))}
          {menu && (
            <div className="shell-nav__footer">
              Aplikacja {menu.appVersion}
              <br />
              {menu.database}
            </div>
          )}
        </nav>
        <section className="shell-page">
          {error ? (
            <Alert tone="error" title="Menu aplikacji niedostępne" action={<Button onClick={() => setAttempt((a) => a + 1)}>Spróbuj ponownie</Button>}>
              {error}
            </Alert>
          ) : !menu || !active || readyFor !== active ? (
            <LoadingIndicator />
          ) : (
            children
          )}
        </section>
      </div>
    </div>
  );
}
