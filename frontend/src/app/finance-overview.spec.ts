import { cashFlow, money, overview, Overview } from './finance-overview';

const data: Overview = {
  today: '2027-01-03',
  accounts: [
    { name: 'Ordinari', amount: '120.05', date: '2026-12-31' },
    { name: 'Reserva', amount: '-0.01', date: '2026-12-31' },
  ],
  receipts: { count: 1, amount: '12.05' },
  expenses: { count: 0, amount: '0' },
  flows: [
    { month: '2026-12-01', incoming: '100.01', outgoing: '40', pending: 2 },
    { month: '2027-01-01', incoming: '15.00', outgoing: '15.00', pending: 0 },
  ],
  spendingFrom: '2026-07-01',
  budget: { start: '2026-07-01', end: '2027-06-30', version: 2, planned: '100', reserve: '10.00' },
  spending: [{ name: 'Neteja', amount: '100.01' }],
};
it('only adds balances from the same closing date and keeps a confirmed zero', () => {
  const first = data.accounts[0];
  expect(overview(data).total).toBe(12004n);
  for (const account of [
    { ...first, date: '2026-12-30' },
    { ...first, date: null, amount: null },
  ]) {
    expect(overview({ ...data, accounts: [first, account] }).total).toBeNull();
  }
  expect(overview({ ...data, accounts: [] }).total).toBeNull();
  expect(overview({ ...data, accounts: [{ ...first, amount: '0.00' }] }).total).toBe(0n);
  expect(money(-1n)).toBe('−0,01 €');
});
it('shows overruns without consuming the reserve or exceeding the gauge', () => {
  expect(overview(data)).toMatchObject({
    spent: 10001n,
    reserve: 1000n,
    remaining: -1n,
    used: '100,01 %',
    width: 100,
  });
  expect(overview({ ...data, budget: null }).remaining).toBeNull();
  expect(overview({ ...data, budget: { ...data.budget!, planned: '0' } }).used).toBeNull();
});
it('preserves the full category total without floating point even for large inputs', () => {
  const spending = Array.from({ length: 8 }, (_, i) => ({
    name: String(i),
    amount: '9007199254740993.99',
  }));
  const result = overview({ ...data, spending });
  expect(result.categories).toHaveLength(6);
  expect(result.categories[5].amount).toBe(2702159776422298197n);
  expect(result.spent).toBe(7205759403792795192n);
});
it('distinguishes gaps and reconciled zeroes across calendar years', () => {
  const flow = cashFlow(data, 3);
  expect(flow.months.map((m) => m.key)).toEqual(['2026-11-01', '2026-12-01', '2027-01-01']);
  expect(flow.months[0].known).toBe(false);
  expect(flow.months[2]).toMatchObject({ known: true, net: 0n });
  expect(flow).toMatchObject({ incoming: 11501n, outgoing: 5500n, net: 6001n, pending: 2 });
  expect(cashFlow({ ...data, flows: [] }, 6).known).toBe(false);
  expect(cashFlow(data, 12).months).toHaveLength(12);
});
