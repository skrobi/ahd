import { describe, expect, it } from 'vitest';
import type { DictionaryColumn } from '../../bridge/contracts/dictionaries';
import { optionsOf } from './DictionaryGrid';

const col = (extra: Partial<DictionaryColumn> = {}): DictionaryColumn => ({
  name: 'Wartość', type: 'text', key: false, required: false, choices: null, lookup: null, note: '', ...extra,
});

const lookups = {
  'project-settings': [{ value: 'USD', label: 'USD' }, { value: 'PAF-STD', label: 'PAF-STD' }],
  'project-settings|Pole kwoty ACTUALS': [{ value: 'USD', label: 'USD' }],
  'project-settings|Przebieg': [{ value: 'PAF-STD', label: 'PAF-STD' }],
};

describe('optionsOf – lista zależna od innej kolumny wiersza (lookupBy)', () => {
  const value = col({ lookup: 'project-settings', lookupBy: 'Parametr' });

  it('pokazuje tylko pozycje wybranego parametru', () => {
    expect(optionsOf(value, lookups, 'Pole kwoty ACTUALS')).toEqual([{ value: 'USD', label: 'USD' }]);
    expect(optionsOf(value, lookups, 'Przebieg')).toEqual([{ value: 'PAF-STD', label: 'PAF-STD' }]);
  });

  it('parametr bez listy albo pusty – wpis tekstem (null)', () => {
    expect(optionsOf(value, lookups, 'Inny')).toBeNull();
    expect(optionsOf(value, lookups, null)).toBeNull();
  });

  it('kolumna bez lookupBy – pełna lista słownika', () => {
    expect(optionsOf(col({ lookup: 'project-settings' }), lookups)).toHaveLength(2);
  });
});
