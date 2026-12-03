import { describe, expect, it } from 'vitest';
import { batchKind, durationSeconds, fileStage, formatSize, statusDetail } from './importStatus';

describe('Import – statusy', () => {
  it('etap pliku ze statusu sprawdzenia i importu', () => {
    expect(fileStage('zostanie zaimportowany')).toBe('toImport');
    expect(fileStage('zostanie pominięty – bez zmian od ostatniego importu')).toBe('toSkip');
    expect(fileStage('3/4 odczyt i zapis wierszy do bazy – 350 000 wierszy · 12 s')).toBe('running');
    expect(fileStage('zaimportowany – 120 wierszy')).toBe('imported');
    expect(fileStage('błąd – brak kolumny')).toBe('error');
    expect(fileStage('wycofany – błąd innego pliku tego samego źródła')).toBe('withdrawn');
    expect(fileStage('nierozpoznany – żadna definicja nie pasuje')).toBe('unrecognized');
    expect(fileStage('przerwany – plik nie zapisany')).toBe('cancelled');
    expect(fileStage('coś innego')).toBe('other');
  });

  it('opis statusu bez decyzji, etap w toku bez zmian', () => {
    expect(statusDetail('zaimportowany – 120 wierszy')).toBe('120 wierszy');
    expect(statusDetail('3/4 odczyt – 10 wierszy')).toBe('3/4 odczyt – 10 wierszy');
    expect(statusDetail('zostanie zaimportowany')).toBe('zostanie zaimportowany');
  });

  it('status importu w historii', () => {
    expect(batchKind('zakończony')).toBe('ok');
    expect(batchKind('zakończony z błędami')).toBe('errors');
    expect(batchKind('przerwany')).toBe('cancelled');
    expect(batchKind('wycofany – zestaw niekompletny')).toBe('errors');
    expect(batchKind('przerwany (brak zakończenia)')).toBe('cancelled');
    expect(batchKind('w toku')).toBe('running');
  });

  it('rozmiar i czas trwania', () => {
    expect(formatSize(950)).toBe('950 B');
    expect(formatSize(12_700)).toBe('12,4 KB');
    expect(formatSize(89_400_000)).toBe('85,3 MB');
    expect(durationSeconds('2026-12-02T08:00:00Z', '2026-12-02T08:02:30Z')).toBe(150);
    expect(durationSeconds('2026-12-02T08:00:00Z', null)).toBeNull();
  });
});
