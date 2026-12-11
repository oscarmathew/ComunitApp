import { budgetComposition } from './budget-composition';

function calculate(amount: string, rate: string | null) {
  return budgetComposition([{ id: 'a', name: 'Aigua', amount }], rate, 'Reserva');
}

it.each([
  ['100', null, 10000n, 0n],
  ['100', '0', 10000n, 0n],
  ['100', '12', 11200n, 1200n],
  ['0,05', '10', 6n, 1n],
  ['0.04', '10', 4n, 0n],
  ['250000', '0.000002', 25000001n, 1n],
  [
    '99999999999999999999999999.99',
    '100',
    19999999999999999999999999998n,
    9999999999999999999999999999n,
  ],
] as const)('computes %s EUR with rate %s', (amount, rate, total, reserve) => {
  const result = calculate(amount, rate);
  expect(result.total).toBe(total);
  expect(result.reserve).toBe(reserve);
  expect(result.rows?.some((row) => row.id === 'reserve')).toBe(rate !== null);
});

it.each(['', '-1', '101', '1e2', '1.0000001', '12%'])('rejects invalid enabled rate %s', (rate) => {
  expect(calculate('100', rate).error).toBe('rate');
});

it.each(['1.001', '-5', '12 EUR', '1e4', '2\n'])('rejects invalid amount %s', (amount) => {
  expect(calculate(amount, null).error).toBe('amount');
});

it('rounds reserve once on the subtotal and uses the inclusive total for chart percentages', () => {
  const result = budgetComposition(
    ['0.05', '0.05'].map((amount, i) => ({ id: String(i), name: String(i), amount })),
    '10',
    'Reserva',
  );
  expect(result.reserve).toBe(1n);
  expect(result.rows?.map((row) => row.percent)).toEqual([45.45, 45.45, 9.09]);
});

it('handles zero total and omits empty categories', () => {
  const result = calculate('', '10');
  expect(result.rows).toEqual([{ id: 'reserve', name: 'Reserva', cents: 0n, percent: 0 }]);
});
