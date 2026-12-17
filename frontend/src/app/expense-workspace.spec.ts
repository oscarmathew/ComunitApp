import { HttpErrorResponse } from '@angular/common/http';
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
  canDelete: true,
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
const noSuggestion = {
  mapping: null,
  confidence: 'none',
  headers: [],
  previewRows: [],
  warnings: [],
};
async function setup() {
  const get = vi.fn(async (url: string): Promise<unknown> => {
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
    if (url.endsWith('/statements/batch-b')) return { ...batch, id: 'batch-b', canDelete: false };
    if (url.endsWith('/statements/batch-a/rows/row-a'))
      return { ...row, categorySuggestion: { id: 'category-a', name: 'Aigua', source: 'Rule' } };
    if (url.endsWith('/statements/batch-a')) return batch;
    if (url.includes('/statements/batch-a/rows?')) return { items: [row], hasNext: false };
    if (url.endsWith('/sepa-batches')) return [];
    if (url.includes('/receipts?'))
      return {
        items: [], page: 1, hasNext: false, count: 0, asOf: '2026-12-08',
        paid: '0.00', issued: '0.00', remaining: '0.00', overdue: '0.00', returned: '0.00',
      };
    return { items: [], hasNext: false };
  });
  const layout = vi.fn(async (_url: string, _body: object): Promise<object> => noSuggestion);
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
  const del = vi.fn(async (_url: string): Promise<object> => ({ batchId: 'batch-a', rowCount: 1 }));
  TestBed.configureTestingModule({
    imports: [ExpenseWorkspace],
    providers: [
      {
        provide: SessionService,
        useValue: {
          get,
          delete: del,
          post: (url: string, body: object) =>
            url.endsWith('/statement-layout') ? layout(url, body) : post(url, body),
        },
      },
    ],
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
  return { fixture, root, get, post, layout, del, click, fill };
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
    'Regles',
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
  await click('Regles');
  expect(active()).toBe('Regles');
  expect(panel()?.getAttribute('aria-labelledby')).toBe(selected()?.id);
  expect(root.querySelector('app-allocation-rules')).not.toBeNull();
});

it('keeps saved SEPA batches as a view of the receipts tab', async () => {
  const { root, click, fixture } = await setup();
  const secondaryLabels = () =>
    [...root.querySelectorAll('[role="tablist"]')[1].querySelectorAll('[role="tab"]')].map((tab) =>
      tab.textContent?.trim(),
    );
  await click('Rebuts');
  await fixture.whenStable();
  expect(secondaryLabels()).toEqual(['Rebuts emesos', 'Lots SEPA']);
  await click('Lots SEPA');
  await fixture.whenStable();
  const selected = root.querySelector('nav[aria-label="Pestanyes d’economia"] [aria-selected="true"]');
  expect(selected?.textContent?.trim()).toBe('Rebuts');
  expect(root.querySelector('app-sepa-batches')).not.toBeNull();
  expect(root.querySelector('app-receipt-register')).toBeNull();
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

const detectedMapping = {
  delimiter: ';',
  dateFormat: 'dd/MM/yyyy',
  decimalSeparator: ',',
  dateColumn: 2,
  descriptionColumn: 3,
  amountColumn: 4,
  debitColumn: null,
  creditColumn: null,
  referenceColumn: null,
  valueDateColumn: null,
  currencyColumn: null,
  emitterColumn: null,
  outflowsAreNegative: true,
  hasHeader: true,
  skipRows: 3,
};
const detected = {
  mapping: detectedMapping,
  confidence: 'medium',
  headers: ['Data', 'Concepte', 'Import'],
  previewRows: [['08/12/2026', 'Aigua', '-12,30']],
  warnings: ['statement.suggest.amountFormatUnknown'],
};
async function openImport(setupResult: Awaited<ReturnType<typeof setup>>) {
  const { fixture, root, click, fill } = setupResult;
  await click('Banc');
  await click('Importa un extracte');
  await fill('#statement-account', 'account-a');
  const select = async (name: string) => {
    const input = root.querySelector<HTMLInputElement>('#statement-file')!;
    Object.defineProperty(input, 'files', {
      configurable: true,
      value: [new File(['Date;Description;Amount'], name)],
    });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
  };
  return { select };
}

it('fills the import form from a detected layout, shows warnings and sends the skipped rows only when needed', async () => {
  const ctx = await setup();
  const { fixture, root, post, layout, click } = ctx;
  layout.mockResolvedValueOnce(detected);
  const { select } = await openImport(ctx);
  await select('fictional.csv');
  expect(layout).toHaveBeenCalledTimes(1);
  expect(layout.mock.calls[0][0]).toBe(
    '/api/communities/community-a/bank-accounts/account-a/statement-layout',
  );
  expect(root.textContent).toContain('Detecció probable');
  expect(root.textContent).toContain('format numèric');
  expect(root.textContent).toContain('Aigua');
  expect(root.querySelector<HTMLInputElement>('#csv-date-col')!.value).toBe('3');
  expect(root.querySelector<HTMLInputElement>('#csv-skip-rows')!.value).toBe('3');
  expect(post).not.toHaveBeenCalled();
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await click('Prepara la revisió');
  const body = post.mock.calls[0][1] as FormData;
  expect(JSON.parse(body.get('mapping') as string)).toEqual(
    expect.objectContaining({ dateColumn: 2, descriptionColumn: 3, amountColumn: 4, skipRows: 3 }),
  );
});

it('does not send skipRows when no rows are skipped', async () => {
  const ctx = await setup();
  const { fixture, root, post, layout, click } = ctx;
  layout.mockResolvedValueOnce({ ...detected, mapping: { ...detectedMapping, skipRows: 0 } });
  const { select } = await openImport(ctx);
  await select('fictional.csv');
  root.querySelector<HTMLInputElement>('#finance-eur')!.click();
  await fixture.whenStable();
  await click('Prepara la revisió');
  const body = post.mock.calls[0][1] as FormData;
  expect(JSON.parse(body.get('mapping') as string)).not.toHaveProperty('skipRows');
});

it('ignores a layout answer that arrives after the file was replaced', async () => {
  const ctx = await setup();
  const { fixture, root, layout } = ctx;
  let resolve!: (value: object) => void;
  layout.mockImplementationOnce(
    () =>
      new Promise<object>((r) => {
        resolve = r;
      }),
  );
  const { select } = await openImport(ctx);
  await select('old.csv');
  await select('new.csv');
  resolve(detected);
  await fixture.whenStable();
  expect(root.textContent).not.toContain('Detecció probable');
  expect(root.querySelector<HTMLInputElement>('#csv-date-col')!.value).not.toBe('3');
});

it('shows a message and keeps the manual form when detection fails', async () => {
  const ctx = await setup();
  const { root, layout } = ctx;
  layout.mockRejectedValueOnce(new Error('boom'));
  const { select } = await openImport(ctx);
  await select('fictional.csv');
  expect(root.textContent).toContain('No s’ha pogut detectar el format');
  expect(root.querySelector('#csv-date-col')).not.toBeNull();
});

it('does not run detection after a saved profile was applied but can be requested by hand', async () => {
  const ctx = await setup();
  const { root, layout, fill, click } = ctx;
  const { select } = await openImport(ctx);
  await select('fictional.csv');
  expect(layout).toHaveBeenCalledTimes(1);
  await fill('#statement-profile', 'profile-a');
  await click('Aplica el perfil');
  await select('other.csv');
  expect(layout).toHaveBeenCalledTimes(1);
  await click('Detecta el format');
  expect(layout).toHaveBeenCalledTimes(2);
  expect(root.querySelector('#csv-skip-rows')).not.toBeNull();
});

it('applies the fixed template layout and offers the template download without importing', async () => {
  const ctx = await setup();
  const { root, post, layout, click } = ctx;
  const { select } = await openImport(ctx);
  await select('fictional.csv');
  await click('Utilitza el format de la plantilla');
  expect(root.querySelector<HTMLInputElement>('#csv-date-col')!.value).toBe('1');
  expect(root.querySelector<HTMLInputElement>('#csv-skip-rows')!.value).toBe('0');
  expect(root.querySelector<HTMLInputElement>('#finance-header')!.checked).toBe(true);
  await select('template.csv');
  expect(layout).toHaveBeenCalledTimes(1);
  expect(post).not.toHaveBeenCalled();
});

describe('deleting a fully pending statement', () => {
  const deleteLabel = 'Elimina l’extracte';
  const deleteButtons = (root: HTMLElement) =>
    [...root.querySelectorAll<HTMLButtonElement>('button')].filter(
      (b) => (b.getAttribute('aria-label') ?? b.textContent?.trim()) === deleteLabel,
    );
  const open = async (ctx: Awaited<ReturnType<typeof setup>>, id = 'batch-a') => {
    ctx.fixture.componentInstance['go']('import-review', id);
    await ctx.fixture.whenStable();
  };

  it('asks for confirmation before sending the DELETE and returns to the list', async () => {
    const ctx = await setup();
    const { fixture, root, del, get } = ctx;
    await open(ctx);
    await ctx.click(deleteLabel);
    expect(del).not.toHaveBeenCalled();
    expect(root.querySelector('[role="alertdialog"]')).not.toBeNull();
    get.mockResolvedValueOnce({ items: [], hasNext: false });
    deleteButtons(root)[0].click();
    await fixture.whenStable();
    expect(del).toHaveBeenCalledTimes(1);
    expect(del).toHaveBeenCalledWith('/api/communities/community-a/statements/batch-a');
    expect(fixture.componentInstance['view']()).toBe('imports');
    expect(root.querySelector('[role="alertdialog"]')).toBeNull();
    expect(root.textContent).toContain('Extracte eliminat');
  });

  it('does not delete when the confirmation is cancelled', async () => {
    const ctx = await setup();
    const { root, del, click } = ctx;
    await open(ctx);
    await click(deleteLabel);
    await click('Cancel·la');
    expect(root.querySelector('[role="alertdialog"]')).toBeNull();
    expect(del).not.toHaveBeenCalled();
  });

  it('offers the action from the list only for deletable statements', async () => {
    const ctx = await setup();
    const { fixture, root, get, del } = ctx;
    get.mockResolvedValueOnce({ items: [batch, { ...batch, id: 'batch-b', canDelete: false }], hasNext: false });
    fixture.componentInstance['go']('imports');
    await fixture.whenStable();
    expect(deleteButtons(root)).toHaveLength(1);
    get.mockResolvedValueOnce({ items: [{ ...batch, canDelete: false }], hasNext: false });
    deleteButtons(root)[0].click();
    await fixture.whenStable();
    deleteButtons(root)[0].click();
    await fixture.whenStable();
    expect(del).toHaveBeenCalledWith('/api/communities/community-a/statements/batch-a');
    expect(root.textContent).toContain('Extracte eliminat');
    expect(deleteButtons(root)).toHaveLength(0);
  });

  it('hides the action when the statement already has reviewed movements', async () => {
    const ctx = await setup();
    await open(ctx, 'batch-b');
    expect(deleteButtons(ctx.root)).toHaveLength(0);
  });

  it('explains a conflict and refreshes the statement', async () => {
    const ctx = await setup();
    const { fixture, root, del, get, click } = ctx;
    await open(ctx);
    del.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
    await click(deleteLabel);
    get.mockResolvedValueOnce({ ...batch, canDelete: false });
    deleteButtons(root)[0].click();
    await fixture.whenStable();
    expect(fixture.componentInstance['view']()).toBe('import-review');
    expect(root.textContent).toContain('no es pot eliminar');
    expect(root.querySelector('[role="alertdialog"]')).toBeNull();
  });
});
it('marks a bank account as preferred with the star and reloads the list', async () => {
  const { fixture, root, get, post } = await setup();
  const list = (preferred: string) => ({
    items: ['account-a', 'account-b'].map((id) => ({
      id,
      name: id,
      currency: 'EUR',
      isPreferred: id === preferred,
    })),
    hasNext: false,
  });
  get.mockResolvedValueOnce(list('account-b'));
  fixture.componentInstance['go']('accounts');
  await fixture.whenStable();
  const stars = () => [...root.querySelectorAll<HTMLButtonElement>('button[aria-pressed]')];
  expect(stars().map((b) => b.getAttribute('aria-pressed'))).toEqual(['false', 'true']);
  expect(stars()[1].getAttribute('aria-label')).toBe('Treu com a compte preferit');
  expect(root.textContent).toContain('Preferit');
  get.mockResolvedValueOnce(list('account-a'));
  stars()[0].click();
  await new Promise((resolve) => setTimeout(resolve));
  await fixture.whenStable();
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/bank-accounts/account-a/preferred',
    { preferred: true },
  );
  expect(stars().map((b) => b.getAttribute('aria-pressed'))).toEqual(['true', 'false']);
});
