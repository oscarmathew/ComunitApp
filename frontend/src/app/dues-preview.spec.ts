import { TestBed } from '@angular/core/testing';
import { DuesPreview } from './dues-preview';
import { SessionService } from './session.service';

it('saves the configuration, confirms the payer and issues receipts only after explicit confirmation', async () => {
  const account = { id: 'main', name: 'Cobrament' };
  const reserve = { id: 'reserve', name: 'Reserva' };
  const amounts = { ordinary: '100.00', reserve: '10.00', total: '110.00', reservePercent: '9.09' };
  const preview = {
    dueDate: '2027-01-05',
    collectionAccount: account,
    reserveAccount: reserve,
    totals: amounts,
    properties: [{ propertyId: 'p', propertyName: '1-1', amounts }],
    excluded: [],
  };
  const post = vi.fn().mockResolvedValue(preview);
  const entry = {
    id: 'closed',
    dueDate: '2027-01-05',
    budgetStart: '2027-01-01',
    budgetVersion: 2,
    collectionName: 'Cobrament',
    reserveName: 'Reserva',
  };
  let revision = 0;
  const get = vi.fn(async (path: string) => {
    if (path.endsWith('/dues/months')) return [];
    if (path.endsWith('/dues/months/closed'))
      return {
        entry,
        properties: [{ due: preview.properties[0], payerName: 'Entrant', receipt: null }],
      };
    if (path.includes('/dues/settings/'))
      return revision
        ? {
            revision,
            collectionAccountId: 'main',
            reserveAccountId: 'reserve',
            rules: [{ categoryId: 'water', ruleId: 'rule' }],
          }
        : { revision: 0, collectionAccountId: null, reserveAccountId: null, rules: [] };
    if (path.endsWith('/budgets'))
      return [
        {
          start: '2027-01-01',
          end: '2027-12-31',
          version: 2,
          approved: true,
          effectiveFrom: '2027-01-01',
          reserveRate: '10.000000',
        },
        { start: '2027-01-01', end: '2027-12-31', version: 3, approved: false, reserveRate: null },
      ];
    if (path.includes('/bank-accounts?')) return { items: [account, reserve], hasNext: false };
    if (path.includes('/allocation-rules?'))
      return {
        items: [{ id: 'rule', name: 'Habitatges', expenseCategoryId: 'water' }],
        hasNext: false,
      };
    return { lines: [{ id: 'water', name: 'Aigua', amount: '1200.00' }] };
  });
  TestBed.configureTestingModule({
    imports: [DuesPreview],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(DuesPreview);
  fixture.componentRef.setInput('communityId', 'c');
  fixture.detectChanges();
  const element: HTMLElement = fixture.nativeElement;
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelectorAll('#dues-budget option')).toHaveLength(2);
  });
  function fill(id: string, value: string) {
    const field = element.querySelector<HTMLInputElement | HTMLSelectElement>('#' + id)!;
    field.value = value;
    field.dispatchEvent(new Event(field instanceof HTMLSelectElement ? 'change' : 'input'));
    fixture.detectChanges();
  }
  fill('dues-budget', '2027-01-01/2');
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector<HTMLSelectElement>('#dues-rule-water')?.value).toBe('rule');
  });
  fill('dues-date', '2027-01-05');
  fill('dues-collection', 'main');
  expect(
    element.querySelector<HTMLOptionElement>('#dues-reserve option[value=main]')?.disabled,
  ).toBe(true);
  fill('dues-reserve', 'reserve');
  element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector('tbody')?.textContent).toContain('10,00 € · 9,09 %');
  });
  expect(post).toHaveBeenCalledWith('/api/communities/c/dues/preview', {
    budgetStart: '2027-01-01',
    budgetVersion: 2,
    dueDate: '2027-01-05',
    collectionAccountId: 'main',
    reserveAccountId: 'reserve',
    rules: [{ categoryId: 'water', ruleId: 'rule' }],
  });
  expect(post).toHaveBeenCalledTimes(1);
  post.mockResolvedValueOnce(1);
  element.querySelector<HTMLButtonElement>('z-card-header button')!.click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).toContain('Comptes i regles desats');
  });
  expect(post).toHaveBeenLastCalledWith('/api/communities/c/dues/settings', {
    expectedRevision: 0,
    preview: post.mock.calls[0][1],
  });
  revision = 1;
  fill('dues-budget', '');
  fill('dues-budget', '2027-01-01/2');
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector<HTMLSelectElement>('#dues-reserve')?.value).toBe('reserve');
  });
  expect(element.querySelector<HTMLInputElement>('#dues-date')?.value).toBe('');
  expect(element.querySelector('tbody')).toBeNull();

  function button(label: string) {
    return Array.from(element.querySelectorAll('button')).find(
      (node) => node.textContent?.trim() === label,
    )!;
  }

  fill('dues-date', '2027-01-05');
  element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(button('Revisa els pagadors')).toBeTruthy();
  });
  post.mockResolvedValueOnce({
    preview,
    reviewToken: 'token',
    properties: [
      {
        due: preview.properties[0],
        payers: [
          { id: 'seller', name: 'Sortint', from: '2020-01-01', to: '2027-01-14' },
          { id: 'buyer', name: 'Entrant', from: '2027-01-15', to: null },
        ],
      },
    ],
  });
  button('Revisa els pagadors').click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(button('Confirma la consolidació')?.disabled).toBe(true);
  });
  fill('due-payer-p', 'buyer');
  expect(button('Confirma la consolidació').disabled).toBe(false);
  post.mockResolvedValueOnce('closed');
  button('Confirma la consolidació').click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).toContain('Venciment consolidat');
    expect(element.querySelector('tbody')?.textContent).toContain('Entrant');
  });
  expect(post).toHaveBeenLastCalledWith('/api/communities/c/dues/months', {
    month: { budgetStart: '2027-01-01', budgetVersion: 2, dueDate: '2027-01-05' },
    reviewToken: 'token',
    payers: [{ propertyId: 'p', ownershipId: 'buyer' }],
  });

  expect(element.textContent).toContain('Pendent d’emetre');
  const before = post.mock.calls.length;
  button('Emet els rebuts').click();
  fixture.detectChanges();
  expect(post).toHaveBeenCalledTimes(before);
  button('Cancel·la').click();
  fixture.detectChanges();
  expect(post).toHaveBeenCalledTimes(before);
  button('Emet els rebuts').click();
  fixture.detectChanges();
  post.mockResolvedValueOnce({
    entry,
    properties: [
      {
        due: preview.properties[0],
        payerName: 'Entrant',
        receipt: { id: 'receipt', issuedAt: '2027-01-03T11:25:00Z' },
      },
    ],
  });
  button('Confirma l’emissió').click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector('z-badge')?.textContent?.trim()).toBe('Emès');
  });
  expect(button('Emet els rebuts')).toBeUndefined();
  expect(post).toHaveBeenLastCalledWith('/api/communities/c/dues/months/closed/receipts', {});
});
