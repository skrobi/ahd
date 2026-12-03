import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { activeScreen, moduleOf, openModule, resetModules, setModules, track } from './modules';

const location = { hash: '' };

beforeEach(() => {
  location.hash = '#/dashboard';
  vi.stubGlobal('window', { location });
  resetModules();
  setModules([
    { key: 'dashboard', label: 'Pulpit', badge: null, route: 'dashboard' },
    { key: 'projects', label: 'Programy', badge: null, route: 'projects' },
    { key: 'master-data', label: 'Słowniki', badge: null, route: 'dictionaries' },
  ]);
});

afterEach(() => vi.unstubAllGlobals());

describe('moduły powłoki', () => {
  it('moduł z pierwszego członu adresu', () => {
    expect(moduleOf('#/projects/PAF/acwp')?.key).toBe('projects');
    expect(moduleOf('/dictionaries/p1s')?.key).toBe('master-data');
    expect(moduleOf('#/dictionaries?x=1')?.key).toBe('master-data');
    expect(moduleOf('#/brak')).toBeUndefined();
  });

  it('aktywny moduł z adresu; adres spoza modułów nie zmienia aktywnego', () => {
    expect(activeScreen()).toBe('dashboard');
    track('#/projects/PAF/structure');
    expect(activeScreen()).toBe('projects');
    track('#/nieznany');
    expect(activeScreen()).toBe('projects');
  });

  it('przejście do modułu wraca do jego ostatniego widoku', () => {
    track('#/projects/PAF/structure');
    track('#/dashboard');
    expect(openModule('projects')).toBe(true);
    expect(location.hash).toBe('#/projects/PAF/structure');
    expect(openModule('master-data')).toBe(true);
    expect(location.hash).toBe('#/dictionaries');
    expect(openModule('cam')).toBe(false);
  });
});
