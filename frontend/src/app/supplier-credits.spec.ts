import { TestBed } from '@angular/core/testing';
import { SessionService } from './session.service';
import { SupplierCredits } from './supplier-credits';

const target = {
  id: 'a',
  description: 'Aigua',
  category: 'Serveis',
  available: '60.00',
  date: '2025-01-03',
  priorYear: true,
};
async function setup(duplicate = false) {
  const get = vi
    .fn()
    .mockResolvedValue({
      available: '40.00',
      revision: 2,
      duplicate,
      options: { items: [target], page: 1, hasNext: false },
      history: [],
    });
  const post = vi.fn().mockResolvedValue('done');
  await TestBed.configureTestingModule({
    imports: [SupplierCredits],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(SupplierCredits);
  fixture.componentRef.setInput('endpoint', '/credit');
  fixture.detectChanges();
  await fixture.whenStable();
  const component = fixture.componentInstance;
  component['select'](target);
  fixture.detectChanges();
  return { component, fixture, post };
}
it('requires valid cents, a reason and acknowledgement before assigning a possible duplicate', async () => {
  const { component, fixture, post } = await setup(true);
  expect(fixture.nativeElement.textContent).toContain('Ajust d’exercicis anteriors');
  const form = component['form'];
  expect(form.controls.amount.value).toBe('40,00');
  form.patchValue({ reason: 'Correcció' });
  await component['submit']();
  form.patchValue({ duplicate: true });
  for (const amount of ['0', '40.01', '1,001', '-1', '1e1']) {
    form.patchValue({ amount });
    await component['submit']();
  }
  form.patchValue({ amount: '12,30', reason: ' ' });
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
  form.patchValue({ reason: ' Acord ' });
  post.mockRejectedValueOnce(new Error());
  await component['submit']();
  await component['submit']();
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post).toHaveBeenCalledWith('/credit', {
    requestId: expect.any(String),
    expense: 'a',
    amount: '12.30',
    available: '60.00',
    reason: 'Acord',
    priorYear: true,
    revision: 2,
    acknowledgeDuplicate: true,
  });
});
it('limits a credit to the refundable part of the selected expense', async () => {
  const { component, post } = await setup();
  component['select']({ ...target, available: '0.01' });
  expect(component['form'].controls.amount.value).toBe('0,01');
  component['form'].patchValue({ reason: 'Error', amount: '0,02' });
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
});
