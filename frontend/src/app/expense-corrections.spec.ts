import { TestBed } from '@angular/core/testing';
import { ExpenseCorrections } from './expense-corrections';
import { SessionService } from './session.service';

async function setup(canClassify = false) {
  const post = vi.fn().mockResolvedValue('new');
  const get = vi.fn().mockResolvedValue({ items: [{ id: 'one', name: 'Aigua' }], hasNext: false });
  await TestBed.configureTestingModule({
    imports: [ExpenseCorrections],
    providers: [{ provide: SessionService, useValue: { post, get } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(ExpenseCorrections);
  fixture.componentRef.setInput('base', '/api/communities/a');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  fixture.componentRef.setInput('expense', {
    id: 'original',
    canClassify,
    classifications: canClassify ? [{ revision: 2 }] : [],
    description: 'Rebut',
    amount: '12.30',
    date: '2026-03-04',
    categoryId: 'one',
    categoryName: 'Aigua',
  });
  fixture.detectChanges();
  const component = fixture.componentInstance;
  return { component, post, get };
}

it('requires a changed value, a reason and exact cents, then reuses the request on retry', async () => {
  const { component, post } = await setup();
  await component['open']('Replace');
  const amount = component['form'].controls.amount;
  expect(amount.value).toBe('12,30');
  component['reason'].setValue('Import erroni');
  for (const value of ['12,3', '012.30', '0', '-1', '1,234']) {
    amount.setValue(value);
    await component['submit']();
  }
  expect(post).not.toHaveBeenCalled();
  amount.setValue('120,31');
  post.mockRejectedValueOnce(new Error('offline'));
  await component['submit']();
  expect(component['error']()).toBeTruthy();
  await component['submit']();
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post.mock.calls[1][0]).toBe('/api/communities/a/expenses/original/corrections');
  expect(post.mock.calls[1][1].replacement.amount).toBe('120.31');
  expect(component['mode']()).toBeNull();
});

it('cancels explicitly without sending a replacement or loading categories', async () => {
  const { component, post, get } = await setup();
  await component['open']('Cancel');
  component['reason'].setValue('  ');
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
  component['reason'].setValue(' Duplicada ');
  await component['submit']();
  expect(get).not.toHaveBeenCalled();
  expect(post.mock.calls[0][1]).toMatchObject({
    action: 'Cancel',
    reason: 'Duplicada',
    replacement: null,
  });
});

it('only sends versioned description and category edits for linked or paid expenses', async () => {
  const { component, post } = await setup(true);
  await component['open']('Cancel');
  expect(component['mode']()).toBeNull();
  await component['open']('Replace');
  component['reason'].setValue('Correcció');
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
  component['form'].controls.description.setValue(' Factura de març ');
  await component['submit']();
  expect(post).toHaveBeenCalledExactlyOnceWith('/api/communities/a/expenses/original/corrections', {
    requestId: expect.any(String),
    revision: 2,
    action: 'Classify',
    reason: 'Correcció',
    classification: { categoryId: 'one', description: 'Factura de març' },
  });
});
