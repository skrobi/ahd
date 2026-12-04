import { describe, expect, it } from 'vitest';
import type { DictionaryColumn, DictionaryRow, DictionaryTable } from '../../../bridge/contracts/dictionaries';
import { ACTUALS_AMOUNT, missing, programParams, settingsSave, sourcesSave } from './programParams';

const col = (name: string): DictionaryColumn => ({ name, type: 'text', key: false, required: false, choices: null, lookup: null, note: '' });
const row = (rowId: number, cells: (string | null)[]): DictionaryRow => ({ rowId, version: 3, cells, inherited: false, problems: [] });
const table = (code: string, columns: string[], rows: DictionaryRow[], lookups: DictionaryTable['lookups'] = {}): DictionaryTable => ({
  code, project: 'PAF', name: code, description: '', columns: columns.map(col), rows, lookups, readAt: '',
});
const sources = (rows: DictionaryRow[]) =>
  table('project-sources', ['Definicja źródła', 'Opis'], rows, { 'project-sources': [{ value: 'ACTUALS_PAF', label: 'ACTUALS_PAF (Actuals_PAF)' }, { value: 'ACTUALS_ZEUS', label: 'ACTUALS_ZEUS (Actuals_zeus)' }] });
const settings = (rows: DictionaryRow[]) => table('project-settings', ['Parametr', 'Wartość', 'Opis'], rows);
const sets = [{ value: 'ValueObjCrcy', label: 'obiekt' }, { value: 'ValueRepCur', label: 'raport' }];

describe('programParams', () => {
  it('reads selected sources and the ACTUALS amount; unknown program sources stay visible to unselect', () => {
    const p = programParams(sources([row(1, ['ACTUALS_PAF', null]), row(2, ['OLD', 'stare'])]), settings([row(5, ['Przebieg', 'T1', null]), row(6, [ACTUALS_AMOUNT, 'ValueRepCur', null])]), sets);
    expect(p.selected).toEqual(['ACTUALS_PAF', 'OLD']);
    expect(p.amount).toBe('ValueRepCur');
    expect(p.sources.map((o) => o.value)).toEqual(['ACTUALS_PAF', 'ACTUALS_ZEUS', 'OLD']);
  });

  it('missing parameters – no sources and no amount row', () => {
    const p = programParams(sources([]), settings([]), sets);
    expect(p.selected).toEqual([]);
    expect(p.amount).toBeNull();
    expect(missing(p.selected, p.amount, sets)).toHaveLength(2);
    expect(missing(['ACTUALS_PAF'], 'Nieznane', sets)).toEqual(['wybierz zestaw walutowy ACTUALS']);
    expect(missing(['ACTUALS_PAF'], 'ValueObjCrcy', sets)).toEqual([]);
  });

  it('sources save keeps selected rows with versions, adds new ones and removes unselected', () => {
    const r = sourcesSave(sources([row(1, ['ACTUALS_PAF', 'opis']), row(2, ['OLD', null])]), ['actuals_paf', 'ACTUALS_ZEUS']);
    expect(r.rows).toEqual([
      { rowId: 1, version: 3, cells: ['ACTUALS_PAF', 'opis'] },
      { rowId: null, version: null, cells: ['ACTUALS_ZEUS', null] },
    ]);
    expect(r.removed).toEqual([{ rowId: 2, version: 3, cells: ['OLD', null] }]);
  });

  it('settings save sets the ACTUALS amount and keeps other parameters', () => {
    const changed = settingsSave(settings([row(5, ['Przebieg', 'T1', null]), row(6, [ACTUALS_AMOUNT, 'ValueObjCrcy', 'x'])]), 'ValueRepCur');
    expect(changed.rows).toEqual([
      { rowId: 5, version: 3, cells: ['Przebieg', 'T1', null] },
      { rowId: 6, version: 3, cells: [ACTUALS_AMOUNT, 'ValueRepCur', 'x'] },
    ]);
    const added = settingsSave(settings([row(5, ['Przebieg', 'T1', null])]), 'ValueObjCrcy');
    expect(added.rows[1]).toEqual({ rowId: null, version: null, cells: [ACTUALS_AMOUNT, 'ValueObjCrcy', null] });
    expect(added.removed).toEqual([]);
  });
});
