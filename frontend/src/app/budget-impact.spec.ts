import { TestBed } from '@angular/core/testing';
import { BudgetImpact } from './budget-impact';
import { SessionService } from './session.service';

async function setup() {
  const get = vi.fn().mockResolvedValue({
    items: [
      { id: 'all', name: 'Totes', expenseCategoryId: null },
      { id: 'homes', name: 'Habitatges', expenseCategoryId: 'heat' },
    ],
    hasNext: false,
  });
  const post = vi.fn().mockResolvedValue({
    periodStart: '2027-07-01',
    previousDate: '2027-06-05',
    previousTotals: { home: '110.00' },
    projection: {
      totals: { total: '132.00', reserve: '12.00' },
      properties: [
        {
          propertyId: 'home',
          propertyName: '1-1',
          amounts: {
            total: '132.00',
            ordinary: '120.00',
            reserve: '12.00',
            reservePercent: '9.09',
          },
        },
      ],
      excluded: [{ propertyId: 'shop', propertyName: 'Local' }],
    },
  });
  TestBed.configureTestingModule({
    imports: [BudgetImpact],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(BudgetImpact);
  fixture.componentRef.setInput('communityId', 'one');
  fixture.componentRef.setInput('start', '2027-01-01');
  fixture.componentRef.setInput('rate', '10,00');
  fixture.componentRef.setInput('parts', [
    { id: 'heat', name: 'Calefacció', amount: '1320,00' },
    { id: 'zero', name: 'Zero', amount: '0' },
  ]);
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  async function click() {
    root.querySelector('button')!.click();
    await fixture.whenStable();
    fixture.detectChanges();
  }
  return { root, click, get, post, fixture };
}

it('simulates positive lines on demand and invalidates the comparison after a rule change', async () => {
  const { root, click, get, post, fixture } = await setup();
  expect(get).not.toHaveBeenCalled();
  await click();
  expect(root.querySelectorAll('select')).toHaveLength(1);
  const select = root.querySelector('select')!;
  expect(select.value).toBe('homes');
  await click();
  expect(post).toHaveBeenCalledWith('/api/communities/one/dues/draft-impact', {
    start: '2027-01-01',
    reserveRate: '10.00',
    lines: [{ id: 'heat', amount: '1320.00' }],
    rules: [{ categoryId: 'heat', ruleId: 'homes' }],
  });
  expect(root.textContent).toContain('+22,00 €');
  expect(root.textContent).toContain('9,09 %');
  expect(root.querySelector('tbody tr:last-child')?.textContent).toContain('—');
  select.value = 'all';
  select.dispatchEvent(new Event('change'));
  fixture.detectChanges();
  expect(root.querySelector('table')).toBeNull();
});
it('prevents a partial projection when no rule is available', async () => {
  const { click, get, post, root } = await setup();
  get.mockResolvedValue({ items: [], hasNext: false });
  await click();
  await click();
  expect(root.textContent).toContain('Cal configurar');
  expect(post).not.toHaveBeenCalled();
});
