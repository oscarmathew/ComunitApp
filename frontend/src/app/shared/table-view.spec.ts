import { TestBed } from '@angular/core/testing';
import { TableView } from './table-view';
import { UiPreferencesStore } from '../ui-preferences.store';
afterEach(() => {
  localStorage.removeItem('comunitapp.ui.table-density');
  localStorage.removeItem('comunitapp.ui.table-page-size');
});
it('persists validated density and page size independently of sorting', () => {
  const store = TestBed.inject(UiPreferencesStore);
  store.setTableDensity('comfortable');
  store.setTablePageSize(25);
  store.setTableDensity('invalid');
  store.setTablePageSize(999);
  expect(store.tableDensity()).toBe('comfortable');
  expect(store.tablePageSize()).toBe(25);
  TestBed.resetTestingModule();
  const restored = TestBed.inject(UiPreferencesStore);
  expect(restored.tableDensity()).toBe('comfortable');
  expect(restored.tablePageSize()).toBe(25);
});
it('uses server lookahead and toggles accessible sort state', () => {
  const table = TestBed.runInInjectionContext(() => new TableView());
  expect(table.read({ items: [{ id: 1 }], page: 1, pageSize: 1, hasNext: false })).toEqual([
    { id: 1 },
  ]);
  expect(table.hasNext()).toBe(false);
  table.sort('name');
  expect(table.ariaSort('name')).toBe('descending');
  table.sort('kind');
  expect(table.ariaSort('kind')).toBe('ascending');
  expect(table.ariaSort('name')).toBe('none');
});
it('keeps preferences working when browser storage is blocked', () => {
  const store = TestBed.inject(UiPreferencesStore);
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new Error('Blocked');
  });
  store.setTableDensity('compact');
  expect(store.tableDensity()).toBe('compact');
  vi.restoreAllMocks();
});
