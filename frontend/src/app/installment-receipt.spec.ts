import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { InstallmentReceipt } from './installment-receipt';
import { SessionService } from './session.service';

async function setup(payers: { id: string; name: string }[]) {
  const post = vi.fn().mockResolvedValue({});
  const get = vi.fn().mockResolvedValue(payers);
  TestBed.configureTestingModule({
    imports: [InstallmentReceipt],
    providers: [{ provide: SessionService, useValue: { post, get } }],
  });
  const fixture = TestBed.createComponent(InstallmentReceipt);
  for (const [key, value] of Object.entries({
    communityId: 'community',
    agreementId: 'agreement',
    number: 2,
    installment: {
      propertyId: 'property',
      propertyName: '1-2',
      dueDate: '2027-03-01',
      amount: '7.25',
      receiptId: null,
      payerName: null,
    },
  }))
    fixture.componentRef.setInput(key, value);
  fixture.detectChanges();
  const element: HTMLElement = fixture.nativeElement;
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).not.toContain('Carregant');
  });
  const confirm = () =>
    [...element.querySelectorAll('button')].find((item) => item.textContent.includes('Confirma'));
  return { fixture, element, confirm, post, get };
}

it('requires a choice for a transfer and submits only the chosen ownership', async () => {
  const { fixture, element, confirm, post, get } = await setup([
    { id: 'old', name: 'Sortint' },
    { id: 'new', name: 'Entrant' },
  ]);
  expect(get).toHaveBeenCalledWith(
    '/api/communities/community/properties/property/assessment-receipts/payers?due=2027-03-01',
  );
  expect(confirm()?.disabled).toBe(true);
  const select = element.querySelector('select')!;
  select.value = 'old';
  select.dispatchEvent(new Event('change'));
  fixture.detectChanges();
  expect(element.textContent).toContain('7,25 €');
  expect(element.textContent).toContain('Pagador del rebut íntegre: Sortint');
  confirm()!.click();
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community/properties/property/assessment-receipts/agreements/agreement/installments/2',
    { ownershipId: 'old' },
  );
});

it('blocks issue for unresolved ownership', async () => {
  const { element, confirm, post } = await setup([]);
  expect(element.textContent).toContain('Revisa les titularitats');
  expect(confirm()).toBeUndefined();
  expect(post).not.toHaveBeenCalled();
});

it('requires explicit confirmation for a single owner and reports duplicate conflicts', async () => {
  const { fixture, element, confirm, post } = await setup([{ id: 'only', name: 'Titular' }]);
  expect(post).not.toHaveBeenCalled();
  expect(confirm()?.disabled).toBe(false);
  post.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
  confirm()!.click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector('[role=alert]')?.textContent).toContain('rebut coincident');
  });
  expect(confirm()).toBeUndefined();
});
