import { TestBed } from '@angular/core/testing';
import { assemblyBudget, BudgetSnapshot, PriorBudget } from './assembly-budget';
import { BudgetReport } from './budget-report';
import { SessionService } from './session.service';

const current: BudgetSnapshot = {
  entry: {
    start: '2027-01-01',
    end: '2027-12-31',
    version: 1,
    approved: false,
    reserveRate: '10.000000',
    meetingDate: null,
    agreement: null,
    reason: null,
    effectiveFrom: null,
  },
  lines: [
    { id: 'a', name: 'Aigua', amount: '100.05' },
    { id: 'b', name: 'Neteja', amount: '30.00' },
  ],
};
const prior: PriorBudget = {
  entry: {
    ...current.entry,
    start: '2026-01-01',
    end: '2026-12-31',
    version: 2,
    approved: true,
    reserveRate: null,
    effectiveFrom: '2026-01-01',
    agreement: 'Acta 1',
    meetingDate: '2026-01-01',
  },
  lines: [
    { id: 'a', name: 'Nom antic', amount: '150.00' },
    { id: 'c', name: 'Llum', amount: '20' },
  ],
  actuals: [
    { id: 'a', name: 'Consum', count: 4, total: '160.35' },
    { id: 'd', name: 'Reparació', count: 1, total: '12.65' },
  ],
  cutoff: '2026-06-30',
};

it('compares by category ID and accounts for new, removed and unplanned categories', () => {
  const report = assemblyBudget(current, prior);
  expect(report.now.total).toBe(14306n);
  expect(report.difference).toBe(-2694n);
  expect(report.spent).toBe(17300n);
  expect(report.rows).toMatchObject([
    { name: 'Aigua', change: -4995n, spent: 16035n },
    { name: 'Neteja', approved: null, change: 3000n },
    { name: 'Llum', amount: null, change: -2000n },
    { name: 'Reparació', amount: null, approved: null, spent: 1265n },
  ]);
});

it('rejects a missing amount even when the reserve adds an extra row', () => {
  const lines = [{ ...current.lines[0], amount: '' }];
  expect(() => assemblyBudget({ ...current, lines }, null)).toThrow('Invalid budget');
});

it('keeps unavailable figures separate from zero and includes a discontinued reserve', () => {
  const zero = {
    ...current,
    entry: { ...current.entry, reserveRate: null },
    lines: [{ id: 'a', name: 'Aigua', amount: '0' }],
  };
  const first = assemblyBudget(zero, null);
  expect(first.rows[0]).toMatchObject({ amount: 0n, share: null, spent: null, change: null });
  const comparison = assemblyBudget(zero, {
    ...prior,
    cutoff: null,
    actuals: [],
    entry: { ...prior.entry, reserveRate: '5' },
  });
  expect(comparison.priorReserve).toBe(true);
  expect(comparison.difference).toBe(-17850n);
  expect(comparison.spent).toBeNull();
});

async function setup(get: ReturnType<typeof vi.fn>, today = '2026-06-30', withPrevious = true) {
  TestBed.configureTestingModule({
    imports: [BudgetReport],
    providers: [{ provide: SessionService, useValue: { get } }],
  });
  const fixture = TestBed.createComponent(BudgetReport);
  for (const [name, value] of Object.entries({
    communityId: 'one',
    communityName: 'Bloc A',
    current,
    previous: withPrevious ? prior.entry : undefined,
    today,
  }))
    fixture.componentRef.setInput(name, value);
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  const wait = async (text: string) =>
    vi.waitFor(() => {
      fixture.detectChanges();
      expect(root.textContent).toContain(text);
    });
  return { root, wait };
}

it('prints the selected draft with a bounded partial year and no duplicate payments', async () => {
  const get = vi
    .fn()
    .mockResolvedValueOnce(prior)
    .mockResolvedValueOnce({ categories: prior.actuals });
  const { root, wait } = await setup(get);
  await wait('Despesa anterior parcial');
  expect(get).toHaveBeenCalledWith('/api/communities/one/budgets/2026-01-01/2');
  expect(get).toHaveBeenCalledWith(
    '/api/communities/one/expense-report?from=2026-01-01&to=2026-06-30&pageSize=1',
  );
  const article = root.querySelector('.assembly-report')!;
  expect(article.textContent).toContain('Esborrany');
  expect(article.textContent).toContain('Bloc A');
  expect(article.textContent).toContain('−26,94 €');
  expect(article.textContent).toContain('10 % sobre');
  expect(article.querySelector('button')).toBeNull();
  const print = vi.spyOn(window, 'print').mockImplementation(() => undefined);
  try {
    root.querySelector('button')!.click();
    expect(print).toHaveBeenCalledOnce();
  } finally {
    print.mockRestore();
  }
});

it('does not request future spending or fabricate totals', async () => {
  const get = vi.fn().mockResolvedValue(prior);
  const { wait } = await setup(get, '2025-12-01');
  await wait('encara no ha començat');
  expect(get).toHaveBeenCalledTimes(1);
});

it('can print the first exercise without comparative data', async () => {
  const get = vi.fn();
  const { wait } = await setup(get, '2026-12-01', false);
  await wait('No hi ha cap pressupost aprovat');
  expect(get).not.toHaveBeenCalled();
});

it('prevents printing a failed comparison and can retry', async () => {
  const get = vi
    .fn()
    .mockRejectedValueOnce(new Error())
    .mockResolvedValueOnce({ categories: [] })
    .mockResolvedValueOnce(prior)
    .mockResolvedValueOnce({ categories: prior.actuals });
  const { root, wait } = await setup(get);
  await wait('Torna-ho a provar');
  expect(root.querySelector('.assembly-report')).toBeNull();
  root.querySelector('button')!.click();
  await wait('173,00 €');
});
