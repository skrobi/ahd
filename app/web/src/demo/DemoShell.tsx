import { useEffect, useRef, useState } from 'react';
import { App } from '../App';
import { ModuleKeys } from '../bridge/contracts/app';
import { Icon, type IconName } from '../ui/icons';

type Module = { key: string; label: string; icon: IconName; route?: string; doc: string };

// Menu jak Shell/ModuleCatalog.cs; route – moduł z ekranem webowym, bez route – ekran WPF (w podglądzie zaślepka).
const modules: Module[] = [
  { key: ModuleKeys.dashboard, label: 'Pulpit', icon: 'grid', route: '/dashboard', doc: '' },
  { key: ModuleKeys.import, label: 'Import RABIT', icon: 'download', route: '/import', doc: '' },
  { key: ModuleKeys.projects, label: 'Programy', icon: 'folder', route: '/projects', doc: '' },
  { key: ModuleKeys.cam, label: 'CAM', icon: 'history', doc: 'estymacje WP, zatwierdzanie, wyniki EV' },
  { key: ModuleKeys.runs, label: 'Przebiegi', icon: 'pulse', doc: 'szablony przebiegów i reguły walidacji' },
  { key: ModuleKeys.masterData, label: 'Słowniki', icon: 'book', route: '/dictionaries', doc: 'słowniki globalne, struktura P1S' },
  { key: ModuleKeys.administration, label: 'Administracja', icon: 'settings', doc: 'definicje źródeł, parsery, lokalizacje RABIT' },
  { key: ModuleKeys.diagnostics, label: 'Diagnostyka', icon: 'activity', doc: 'test stosu, migracje bazy' },
  { key: ModuleKeys.webPreview, label: 'Nowy interfejs', icon: 'sparkle', route: '/preview', doc: '' },
];

let navigateHandler: (key: string) => void = () => undefined;
let wpfPageHandler: (page: { title: string; doc: string } | null) => void = () => undefined;

/** Strona WPF modułu w miejscu ekranu webowego (np. ekran programu otwarty z listy) – w podglądzie zaślepka z „Wróć”. */
export function showWpfPage(title: string, doc: string): void {
  wpfPageHandler({ title, doc });
}

/** Shell.Navigate z ekranu webowego (atrapa) → przełączenie menu, jak INavigator w aplikacji. */
export function shellNavigate(key: string): void {
  navigateHandler(key);
}

export function DemoShell() {
  const [active, setActiveKey] = useState<string>(ModuleKeys.dashboard);
  // W aplikacji każdy moduł webowy ma własny ekran (WebView2) i zachowuje swój widok; w podglądzie – jeden React,
  // więc adres (#trasa) modułu jest zapamiętywany przy przełączaniu.
  const hashes = useRef<Record<string, string>>({});
  const [wpfPage, setWpfPage] = useState<{ title: string; doc: string } | null>(null);
  const activeRef = useRef(active);
  const setActive = (key: string) => {
    const previous = activeRef.current;
    if (previous === key) return;
    if (modules.find((m) => m.key === previous)?.route) hashes.current[previous] = window.location.hash;
    const route = modules.find((m) => m.key === key)?.route;
    if (route) window.location.hash = hashes.current[key] ?? `#${route}`;
    activeRef.current = key;
    setActiveKey(key);
    setWpfPage(null);
  };
  const [collapsed, setCollapsed] = useState(() => window.innerWidth < 720);
  useEffect(() => {
    navigateHandler = (key) => {
      if (modules.some((m) => m.key === key)) setActive(key);
    };
    wpfPageHandler = setWpfPage;
  });
  const current = modules.find((m) => m.key === active)!;

  return (
    <div className="demo-window">
      <header className="demo-envbar">
        <strong className="demo-brand">PZL-EV</strong>
        <span className="muted demo-tagline">Pipeline EV · PZL Mielec</span>
        <span className="demo-spacer" />
        <span className="demo-env">TEST</span>
        <span className="muted demo-user">PZL\programista</span>
      </header>
      <div className="demo-main">
        <nav className={`demo-nav${collapsed ? ' is-collapsed' : ''}`} aria-label="Moduły">
          <button type="button" className="demo-nav__item" onClick={() => setCollapsed((c) => !c)} title="Zwiń / rozwiń menu" aria-label="Zwiń / rozwiń menu">
            <Icon name="menu" />
          </button>
          {modules.map((m) => (
            <button
              key={m.key}
              type="button"
              className="demo-nav__item"
              aria-current={m.key === active ? 'page' : undefined}
              title={m.label}
              onClick={() => setActive(m.key)}
            >
              <Icon name={m.icon} />
              <span className="demo-nav__label">{m.label}</span>
            </button>
          ))}
          <div className="demo-nav__footer">
            Aplikacja 0.60.0
            <br />
            Baza: atrapa – dane testowe
          </div>
        </nav>
        <section className="demo-page">
          {/* Ekran webowy zostaje zamontowany (zachowuje stan), jak ekran modułu w powłoce WPF. */}
          <div className="demo-host" hidden={!current.route || wpfPage !== null}>
            <App />
          </div>
          {current.route && wpfPage && (
            <div className="ui-card ui-card__body demo-wpf">
              <h1 className="demo-wpf__title">{wpfPage.title}</h1>
              <p className="muted">W PZL-EV.exe w tym miejscu otwiera się dotychczasowy ekran WPF ({wpfPage.doc}). „Wróć” na tym ekranie wraca do nowego ekranu.</p>
              <button type="button" className="ui-btn ui-btn--primary" onClick={() => setWpfPage(null)}>
                Wróć
              </button>
            </div>
          )}
          {!current.route && (
            <div className="ui-card ui-card__body demo-wpf">
              <h1 className="demo-wpf__title">{current.label}</h1>
              <p className="muted">
                W PZL-EV.exe w tym miejscu działa dotychczasowy ekran WPF ({current.doc}). Podgląd pokazuje tylko ekrany przeniesione
                do nowego interfejsu.
              </p>
              <button type="button" className="ui-btn ui-btn--primary" onClick={() => setActive(ModuleKeys.webPreview)}>
                Wróć do „Nowy interfejs”
              </button>
            </div>
          )}
        </section>
      </div>
    </div>
  );
}
