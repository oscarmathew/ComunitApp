import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { SessionService } from './session.service';
import { AssessmentReceipts } from './assessment-receipts';

it('requires an explicit whole-receipt payer when a property changes hands', async () => {
  const people = [
    { id: 'old', name: 'Sortint' },
    { id: 'new', name: 'Entrant' },
  ];
  const get = vi.fn(async (path: string) => (path.includes('/payers?') ? people : []));
  const post = vi.fn().mockResolvedValue({});
  TestBed.configureTestingModule({
    imports: [AssessmentReceipts],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(AssessmentReceipts);
  fixture.componentRef.setInput('communityId', 'community');
  fixture.componentRef.setInput('propertyId', 'property');
  const element: HTMLElement = fixture.nativeElement;
  fixture.detectChanges();
  function button(text: string) {
    return [...(openFormModal() ?? element).querySelectorAll('button')].find(
      (item) => item.textContent.trim() === text,
    )!;
  }
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(button('Emet un rebut').disabled).toBe(false);
  });
  button('Emet un rebut').click();
  fixture.detectChanges();
  for (const [id, value] of [
    ['reference', 'Acta 1'],
    ['due', '2028-03-01'],
    ['amount', '100,01'],
  ]) {
    const input = (openFormModal() ?? element).querySelector<HTMLInputElement>('#receipt-' + id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }
  (openFormModal() ?? element)
    .querySelector('form')!
    .dispatchEvent(new Event('submit', { cancelable: true }));
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(button('Confirma l’emissió')?.disabled).toBe(true);
  });
  expect(post).not.toHaveBeenCalled();
  const select = (openFormModal() ?? element).querySelector<HTMLSelectElement>('#receipt-payer')!;
  select.value = 'old';
  select.dispatchEvent(new Event('change'));
  fixture.detectChanges();
  expect((openFormModal() ?? element).textContent).toContain('Pagador del rebut íntegre: Sortint');
  button('Confirma l’emissió').click();
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community/properties/property/assessment-receipts',
    {
      reference: 'Acta 1',
      dueDate: '2028-03-01',
      amount: '100.01',
      reason: null,
      ownershipId: 'old',
      expectedVersion: 0,
    },
  );
});
