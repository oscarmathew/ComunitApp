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
    if (url.includes('/statement-profiles?'))
      return { items: [{ id: 'profile-a', name: 'Format mensual' }], hasNext: false };
    if (url.endsWith('/statement-profiles/profile-a'))
      return {
        id: 'profile-a',
        name: 'Format mensual',
        currency: 'EUR',
        formatVersion: 1,
        mapping: {
          delimiter: '\t',
          dateFormat: 'yyyy-MM-dd',
          decimalSeparator: '.',
          dateColumn: 1,
          descriptionColumn: 0,
          amountColumn: null,
          debitColumn: 2,
          creditColumn: 3,
          referenceColumn: 4,
          valueDateColumn: 5,
          currencyColumn: 6,
          emitterColumn: 7,
          outflowsAreNegative: false,
          hasHeader: false,
        },
      };
    if (url.includes('/expense-categories?'))
      return { items: [{ id: 'category-a', name: 'Aigua' }], hasNext: false };
    if (url.includes('/bank-accounts?'))
      return { items: [{ id: 'account-a', name: 'Compte', currency: 'EUR' }], hasNext: false };
    if (url.endsWith('/expenses/expense-new')) return expense;
    if (url.includes('/expense-payments?'))
      return {
        available: '12.30', revision: 0, duplicate: false, linkedExpense: 'row-a',
        history: [], options: { items: [], page: 1, hasNext: false },
      };
    if (url.endsWith('/statements/batch-b/rows/row-b')) return { ...row, id: 'row-b', status: 'Paid' };
    if (url.endsWith('/statements/batch-b')) return { ...batch, id: 'batch-b' };
    if (url.endsWith('/statements/batch-a/rows/row-a'))
      return { ...row, categorySuggestion: { id: 'category-a', name: 'Aigua', source: 'Rule' } };
    if (url.endsWith('/statements/batch-a')) return batch;
    if (url.includes('/statements/batch-a/rows?')) return { items: [row], hasNext: false };
    return { items: [], hasNext: false };
  });
  const post = vi.fn(async (url: string, _body: object) =>
    url.endsWith('/statement-workbook')
      ? {
          sheets: [
            { id: '1', name: 'Gener' },
            { id: '2', name: 'Febrer' },
          ],
        }
      : url.endsWith('/review')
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
  await click('Banc');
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
  expect(root.querySelector<HTMLSelectElement>('#review-category')!.value).toBe('category-a');
  expect(root.textContent).toContain('Categoria desada');
  expect(post).toHaveBeenCalledTimes(1);
  root.querySelector<HTMLInputElement>('#remember-statement-category')!.click();
  await fixture.whenStable();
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
      rememberCategory: true,
    }),
  );
  expect(root.textContent).toContain('La despesa ja està registrada');
  expect(root.querySelector('#statement-action')).toBeNull();
  await vi.waitFor(() => expect(root.textContent).toContain('Disponible per assignar'));
  expect(post).toHaveBeenCalledTimes(2);
});
it('clears selected bank files and lookup choices on a community change', async () => {
  const { fixture, root, post, click } = await setup();
  await click('Banc');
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

it('applying a saved profile fills all columns, requires EUR confirmation again and leaves the file unsubmitted', async () => {
  const { fixture, root, post, fill, click } = await setup();
  await click('Banc');
  await click('Importa un extracte');
  await fill('#statement-account', 'account-a');
  const file = root.querySelector<HTMLInputElement>('#statement-file')!;
  Object.defineProperty(file, 'files', { value: [new File(['test'], 'fictional.csv')] });
  file.dispatchEvent(new Event('change'));
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await fill('#statement-profile', 'profile-a');
  await click('Aplica el perfil');
  expect(post).not.toHaveBeenCalled();
  expect(root.querySelector<HTMLInputElement>('#finance-eur')!.checked).toBe(false);
  expect(root.querySelector<HTMLSelectElement>('#csv-layout')!.value).toBe('separate');
  expect(root.querySelector<HTMLInputElement>('#csv-date-col')!.value).toBe('2');
  expect(root.querySelector<HTMLInputElement>('#csv-currency-col')!.value).toBe('7');
  expect(root.querySelector<HTMLInputElement>('#csv-emitter-col')!.value).toBe('8');
  expect(root.querySelector<HTMLInputElement>('#finance-header')!.checked).toBe(false);
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await click('Prepara la revisió');
  const body = post.mock.calls[0][1] as FormData;
  expect(JSON.parse(body.get('mapping') as string)).toEqual(
    expect.objectContaining({
      delimiter: '\t',
      dateFormat: 'yyyy-MM-dd',
      dateColumn: 1,
      amountColumn: null,
      debitColumn: 2,
      creditColumn: 3,
      referenceColumn: 4,
      valueDateColumn: 5,
      currencyColumn: 6,
      emitterColumn: 7,
      hasHeader: false,
      outflowsAreNegative: false,
    }),
  );
});

it('inspects workbook sheets without importing and submits only the explicitly selected sheet after EUR reconfirmation', async () => {
  const { fixture, root, post, fill, click } = await setup();
  await click('Banc');
  await click('Importa un extracte');
  await fill('#statement-account', 'account-a');
  const input = root.querySelector<HTMLInputElement>('#statement-file')!;
  Object.defineProperty(input, 'files', {
    value: [new File(['fake workbook bytes'], 'fictional.xlsx')],
  });
  input.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  expect(post).toHaveBeenCalledTimes(1);
  expect(post.mock.calls[0][0]).toBe(
    '/api/communities/community-a/bank-accounts/account-a/statement-workbook',
  );
  expect(root.querySelector('#csv-delimiter')).toBeNull();
  expect(root.querySelector<HTMLSelectElement>('#statement-worksheet')!.value).toBe('');
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await fill('#statement-worksheet', '2');
  expect(root.querySelector<HTMLInputElement>('#finance-eur')!.checked).toBe(false);
  expect(
    [...root.querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent?.trim() === 'Prepara la revisió',
    )!.disabled,
  ).toBe(true);
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await click('Prepara la revisió');
  expect(post).toHaveBeenCalledTimes(2);
  const body = post.mock.calls[1][1] as FormData;
  expect(body.get('sheetId')).toBe('2');
  expect(post.mock.calls.every((call) => !call[0].endsWith('/expenses'))).toBe(true);
});
it('discards workbook metadata after replacing the file or changing community', async () => {
  const { fixture, root, post, fill, click } = await setup();
  await click('Banc');
  await click('Importa un extracte');
  await fill('#statement-account', 'account-a');
  let resolve!: (value: { sheets: { id: string; name: string }[] }) => void;
  post.mockImplementationOnce(
    () =>
      new Promise((r) => {
        resolve = r;
      }),
  );
  const input = root.querySelector<HTMLInputElement>('#statement-file')!;
  Object.defineProperty(input, 'files', {
    configurable: true,
    value: [new File(['fake workbook'], 'old.xlsx')],
  });
  input.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  Object.defineProperty(input, 'files', {
    configurable: true,
    value: [new File(['csv'], 'new.csv')],
  });
  input.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  resolve({ sheets: [{ id: '1', name: 'Private old sheet' }] });
  await fixture.whenStable();
  expect(root.querySelector('#statement-worksheet')).toBeNull();
  expect(root.textContent).not.toContain('Private old sheet');
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect(root.textContent).not.toContain('new.csv');
  expect(post).toHaveBeenCalledTimes(1);
});

it('groups economic views under primary tabs and keeps the selected tab on child views', async () => {
  const { root, click, fixture } = await setup();
  const tabs = root.querySelector('nav[aria-label="Pestanyes d’economia"]')!;
  const selected = () =>
    tabs.querySelector<HTMLButtonElement>('[role="tab"][aria-selected="true"]');
  const active = () => selected()?.textContent?.trim();
  const secondary = (label: string) => {
    const groups = root.querySelectorAll('[role="tablist"]');
    expect(groups).toHaveLength(2);
    for (const group of groups) {
      expect(group.getAttribute('data-variant')).toBe('line');
      expect(group.querySelectorAll('[data-active]')).toHaveLength(1);
    }
    const tab = groups[1].querySelector<HTMLButtonElement>('[role="tab"][aria-selected="true"]')!;
    expect(tab.textContent?.trim()).toBe(label);
    const target = root.querySelector('[id="' + tab.getAttribute('aria-controls') + '"]');
    expect(target?.getAttribute('role')).toBe('tabpanel');
    expect(target?.getAttribute('aria-labelledby')).toBe(tab.id);
    return tab;
  };
  const panel = () => root.querySelector('[role="tabpanel"]');
  expect([...tabs.querySelectorAll('button')].map((button) => button.textContent?.trim())).toEqual([
    'Visió general',
    'Despeses',
    'Pressupost',
    'Quotes',
    'Derrames',
    'Rebuts',
    'Banc',
  ]);
  expect(active()).toBe('Despeses');
  expect(panel()?.id).toBe(selected()?.getAttribute('aria-controls'));
  expect(panel()?.getAttribute('aria-labelledby')).toBe(selected()?.id);
  secondary('Registre').dispatchEvent(new KeyboardEvent('keydown', { key: 'End' }));
  await fixture.whenStable();
  secondary('Categories');
  expect(active()).toBe('Despeses');
  expect(root.querySelector('app-expense-categories')).not.toBeNull();
  await click('Banc');
  expect(active()).toBe('Banc');
  secondary('Extractes');
  await click('Comptes bancaris');
  expect(active()).toBe('Banc');
  await click('Afegeix un compte');
  secondary('Comptes bancaris');
  expect(active()).toBe('Banc');
  await click('Banc');
  expect(root.querySelector('#bank-account-name')).toBeNull();
  expect(active()).toBe('Banc');
  await click('Regles de repartiment');
  expect(active()).toBeUndefined();
  expect(panel()).toBeNull();
  expect(root.querySelector('app-allocation-rules')).not.toBeNull();
});

it('opens linked evidence and payment debits independently without writing to the bank statement', async () => {
  const { fixture, get, click, post } = await setup();
  const detail = {
    ...expense,
    statementLinks: [{ batch: 'batch-a', row: 'row-a', date: row.date, account: 'Compte', rowNumber: 2 }],
    payments: [{ id: 'payment', batch: 'batch-b', debit: 'row-b', account: 'Compte', date: row.date,
      amount: '2.30', recordedAt: expense.createdAt }],
  };
  for (const [label, batchId, rowId] of [['Veure moviment', 'batch-a', 'row-a'], ['Veure càrrec', 'batch-b', 'row-b']]) {
    get.mockResolvedValueOnce(detail);
    fixture.componentInstance['go']('expense-view', expense.id);
    await fixture.whenStable();
    await click(label);
    expect(get).toHaveBeenCalledWith('/api/communities/community-a/statements/' + batchId + '/rows/' + rowId);
  }
  expect(post).not.toHaveBeenCalled();
});
