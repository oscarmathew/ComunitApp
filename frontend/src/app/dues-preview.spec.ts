import { TestBed } from '@angular/core/testing';
import { DuesPreview } from './dues-preview';
import { SessionService } from './session.service';

it('sends the budget version, applicable rule and distinct accounts and displays the effective reserve percentage', async () => {
  const account = { id: 'main', name: 'Cobrament' };
  const reserve = { id: 'reserve', name: 'Reserva' };
  const amounts = { ordinary: '100.00', reserve: '10.00', total: '110.00', reservePercent: '9.09' };
  const post = vi.fn().mockResolvedValue({
    dueDate: '2027-01-05',
    collectionAccount: account,
    reserveAccount: reserve,
    totals: amounts,
    properties: [{ propertyId: 'p', propertyName: '1-1', amounts }],
    excluded: [],
  });
  let revision = 0;
  const get = vi.fn(async (path: string) => {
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
});
