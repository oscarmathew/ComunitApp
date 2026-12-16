import { applicable, elapsed, execution, usage } from './budget-execution';

const year = {
  start: '2026-07-01',
  end: '2027-06-30',
  approved: true,
  version: 2,
  effectiveFrom: '2026-07-01',
};
it('applies only the approved version effective at the inclusive cutoff', () => {
  const versions = [
    year,
    { ...year, version: 4, effectiveFrom: '2027-01-01' },
    { ...year, approved: false, version: 5 },
  ];
  expect(applicable(versions, year.start, '2026-12-31')?.version).toBe(2);
  expect(applicable(versions, year.start, '2027-01-01')?.version).toBe(4);
  expect(applicable(versions, '2025-07-01', '2026-01-01')).toBeUndefined();
  expect(applicable(versions, year.start, '2026-06-30')).toBeUndefined();
});

it('includes the last day and leap days for a non-calendar exercise', () => {
  expect(elapsed('2023-07-01', '2024-06-30', '2023-12-30')).toBe(50);
  expect(elapsed(year.start, year.end, year.end)).toBe(100);
});

it('matches immutable categories by id, includes unplanned and keeps unspent lines', () => {
  const result = execution(
    [
      { id: 'a', name: 'Aigua', amount: '100.00' },
      { id: 'b', name: 'Ascensor', amount: '0.00' },
      { id: 'c', name: 'Llum', amount: '1.01' },
    ],
    [
      { id: 'a', name: 'Nom nou', count: 3, total: '100.01' },
      { id: 'd', name: 'Aigua', count: 1, total: '2.20' },
      { id: 'b', name: 'Ascensor', count: 1, total: '0.01' },
    ],
  );
  expect(result.balance).toBe(-121n);
  expect(result.rows[0]).toMatchObject({
    name: 'Aigua',
    percent: '100,01 %',
    width: 100,
    balance: -1n,
  });
  expect(result.rows[1]).toMatchObject({ unplanned: false, percent: null, balance: -1n });
  expect(result.rows[2]).toMatchObject({ count: 0, width: 0, balance: 101n });
  expect(result.rows[3]).toMatchObject({ unplanned: true, percent: null });
});

it('keeps aggregated cents exact and never divides by zero', () => {
  const result = execution(
    [],
    [{ id: 'd', name: 'Altres', count: 10, total: '100000000000000000000000000.01' }],
  );
  expect(result.spent).toBe(10000000000000000000000000001n);
  expect(result.percent).toBeNull();
  expect(usage(1n, 32n)).toBe('3,13 %');
  expect(() => execution([{ id: 'd', name: 'Altres', amount: '1.001' }], [])).toThrow();
});

it('accepts a negative net amount for a filtered period without drawing negative widths', () => {
  const result = execution(
    [{ id: 'a', name: 'Aigua', amount: '100.00' }],
    [{ id: 'a', name: 'Aigua', count: 1, total: '-0.01' }],
  );
  expect(result.balance).toBe(10001n);
  expect(result.rows[0].width).toBe(0);
  expect(result.percent).toBe('−0,01 %');
});
