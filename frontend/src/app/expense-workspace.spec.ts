import { TestBed } from '@angular/core/testing';
import { ExpenseWorkspace } from './expense-workspace';
import { SessionService } from './session.service';
const expense = {
  id: 'expense-new',
  categoryId: 'category-a',
  categoryName: 'Aigua',
  date: '2026-12-08',
  description: 'Aigua',
  amount: '12.30',
  currency: 'EUR',
  origin: 'Manual',
  createdAt: '2026-12-08T12:00:00Z',
};
const batch = {
  id: 'batch-a',
  accountId: 'account-a',
  accountName: 'Compte',
  createdAt: '2026-12-08T12:00:00Z',
  rowCount: 1,
  pendingCount: 1,
  invalidCount: 0,
};
const row = {
  id: 'row-a',
  rowNumber: 2,
  date: '2026-12-08',
  valueDate: null,
  description: 'Aigua',
  amount: '-12.3',
  reference: 'R',
  errors: [],
  status: 'Pending',
  expenseId: null,
  version: 1,
  note: null,
  candidates: [expense],
  similarRows: [],
  moreCandidates: false,
  possibleMatch: true,
};
async function setup() {
  const get = vi.fn(async (url: string) => {
    if (url.includes('/expense-categories?'))
      return { items: [{ id: 'category-a', name: 'Aigua' }], hasNext: false };
    if (url.includes('/bank-accounts?'))
      return { items: [{ id: 'account-a', name: 'Compte', currency: 'EUR' }], hasNext: false };
    if (url.endsWith('/expenses/expense-new')) return expense;
    if (url.endsWith('/statements/batch-a/rows/row-a')) return row;
    if (url.endsWith('/statements/batch-a')) return batch;
    if (url.includes('/statements/batch-a/rows?')) return { items: [row], hasNext: false };
    return { items: [], hasNext: false };
  });
  const post = vi.fn(async (url: string, _body: object) =>
    url.endsWith('/review')
      ? { ...row, status: 'Created', expenseId: 'row-a', version: 2 }
      : url.includes('/bank-accounts/account-a/statements')
        ? { batchId: 'batch-a', existing: false }
        : expense,
  );
  TestBed.configureTestingModule({
    imports: [ExpenseWorkspace],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(ExpenseWorkspace);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...root.querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => (b.getAttribute('aria-label') ?? b.textContent?.trim()) === label)!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const e = root.querySelector<HTMLInputElement | HTMLSelectElement>(id)!;
    e.value = value;
    e.dispatchEvent(new Event(e.tagName === 'SELECT' ? 'change' : 'input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}
it('validates cents and keeps the idempotency key across a failed manual submission', async () => {
  const { root, post, click, fill } = await setup();
  await click('Registra una despesa');
  await fill('#expense-date', '2026-12-08');
  await fill('#expense-description', 'Aigua');
  await fill('#expense-category', 'category-a');
  await fill('#expense-amount', '12,301');
  expect(root.querySelector<HTMLButtonElement>('button[type=submit]')!.disabled).toBe(true);
  await fill('#expense-amount', '12,30');
  post.mockRejectedValueOnce(new Error('Offline'));
  await click('Registra la despesa');
  expect(post).toHaveBeenLastCalledWith(
    '/api/communities/community-a/expenses',
    expect.objectContaining({ amount: '12.30', currency: 'EUR' }),
  );
  const key = (post.mock.calls[0] as unknown as [string, { requestId: string }])[1].requestId;
  await click('Registra la despesa');
  expect((post.mock.calls[1] as unknown as [string, { requestId: string }])[1].requestId).toBe(key);
});
it('preparing and inspecting a CSV never posts an expense and duplicate creation needs explicit acknowledgement', async () => {
  const { fixture, root, post, click, fill } = await setup();
  await click('Extractes');
  await click('Importa un extracte');
  await fill('#statement-account', 'account-a');
  const file = root.querySelector<HTMLInputElement>('#statement-file')!;
  Object.defineProperty(file, 'files', {
    value: [
      new File(['Date;Description;Amount\n08/12/2026;Aigua;-12,30'], 'fictional.csv', {
        type: 'text/csv',
      }),
    ],
  });
  file.dispatchEvent(new Event('change'));
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await click('Prepara la revisió');
  await vi.waitFor(() => expect(root.querySelector('tbody')?.textContent).toContain('Aigua'));
  expect(post).toHaveBeenCalledTimes(1);
  expect(post.mock.calls[0][0]).toBe(
    '/api/communities/community-a/bank-accounts/account-a/statements',
  );
  await click('Revisa la fila');
  await vi.waitFor(() => expect(root.querySelector('#statement-action')).not.toBeNull());
  expect(post).toHaveBeenCalledTimes(1);
  await fill('#statement-action', 'Create');
  await fill('#review-category', 'category-a');
  expect(root.querySelector<HTMLButtonElement>('button[type=submit]')!.disabled).toBe(true);
  root.querySelector<HTMLInputElement>('#finance-acknowledge')!.click();
  await fixture.whenStable();
  await click('Confirma aquesta acció');
  expect(post).toHaveBeenCalledTimes(2);
  expect(post).toHaveBeenLastCalledWith(
    '/api/communities/community-a/statements/batch-a/rows/row-a/review',
    expect.objectContaining({
      version: 1,
      action: 'Create',
      categoryId: 'category-a',
      acknowledgePossibleDuplicate: true,
    }),
  );
  expect(root.textContent).toContain('La despesa ja està registrada');
  expect(root.querySelector('form')).toBeNull();
});
it('clears selected bank files and lookup choices on a community change', async () => {
  const { fixture, root, post, click } = await setup();
  await click('Extractes');
  await click('Importa un extracte');
  const file = root.querySelector<HTMLInputElement>('#statement-file')!;
  Object.defineProperty(file, 'files', { value: [new File(['test'], 'private-file.csv')] });
  file.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  expect(root.textContent).toContain('private-file.csv');
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect(root.textContent).not.toContain('private-file.csv');
  expect(post).not.toHaveBeenCalled();
});
