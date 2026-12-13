import { nextStart, previousApproval, rollover } from './budget-rollover';

const prior = {
  start: '2023-07-01',
  end: '2024-06-30',
  version: 2,
  approved: true,
  effectiveFrom: '2023-07-01',
};

it('continues a civil year across leap days and year boundaries', () => {
  expect(nextStart('2024-02-28')).toBe('2024-02-29');
  expect(nextStart('2024-02-29')).toBe('2024-03-01');
  expect(nextStart('2025-12-31')).toBe('2026-01-01');
});

it('takes the last approval of the contiguous exercise even with a newer draft', () => {
  const versions = [
    { ...prior, version: 5, approved: false },
    prior,
    { ...prior, version: 4, effectiveFrom: '2024-01-01' },
  ];
  expect(previousApproval(versions, '2024-07-01')?.version).toBe(4);
  expect(previousApproval(versions, '2024-07-02')).toBeUndefined();
  expect(previousApproval(versions.slice(0, 1), '2024-07-01')).toBeUndefined();
});

it('uses current category names, keeps explicit zero and identifies extras and missing IDs', () => {
  const catalog = [
    { id: 'a', name: 'Aigua', amount: '' },
    { id: 'b', name: 'Llum', amount: '' },
  ];
  const lines = [
    { id: 'a', name: 'Consum', amount: '0.00' },
    { id: 'c', name: 'Llum', amount: '8.22' },
  ];
  const result = rollover(catalog, lines, { categories: [{ id: 'b', total: '125.16' }] });
  expect(result.parts).toEqual([{ id: 'a', name: 'Aigua', amount: '0.00' }]);
  expect(result.unavailable).toEqual(['Llum']);
  expect(result.extra).toEqual([catalog[1]]);
  expect(result.actual.get('a')).toBeUndefined();
  expect(result.actual.get('b')).toBe('125.16');
  expect(lines[0].name).toBe('Consum');
});
