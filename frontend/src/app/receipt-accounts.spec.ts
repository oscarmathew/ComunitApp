import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ReceiptAccounts } from './receipt-accounts';
import { SessionService } from './session.service';

const row = (id: string, blocker: 'batch' | 'paid' | null = null) => ({
  id,
  property: 'p',
  propertyName: '1r 1a',
  payerName: 'Pagador Prova',
  dueDate: '2027-02-05',
  amount: '100.00',
  remaining: '100.00',
  accountId: 'old',
  accountName: 'Compte antic',
  version: 0,
  blocker,
});

async function setup(profileAccountId: string | null = 'new') {
  const post = vi.fn().mockResolvedValue(1);
  const get = vi.fn((url: string) =>
    Promise.resolve(
      url.endsWith('/accounts/pending')
        ? {
            profileAccountId,
            accounts: ['old', 'new', 'other'].map((id) => ({ id, name: 'Compte ' + id })),
            items: [row('r1'), row('r2', 'batch')],
            truncated: false,
          }
        : [
            {
              version: 0,
              accountId: 'old',
              accountName: 'Compte old',
              previousAccountName: null,
              reason: null,
              actor: 'u',
              actorName: 'Admin',
              recordedAt: '2027-01-01T10:00:00Z',
            },
            {
              version: 1,
              accountId: 'new',
              accountName: 'Compte new',
              previousAccountName: 'Compte old',
              reason: 'Canvi de banc',
              actor: 'u',
              actorName: 'Admin',
              recordedAt: '2027-01-02T10:00:00Z',
            },
          ],
    ),
  );
  await TestBed.configureTestingModule({
    imports: [ReceiptAccounts],
    providers: [{ provide: SessionService, useValue: { post, get } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(ReceiptAccounts);
  fixture.componentRef.setInput('communityId', 'a');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return { fixture, component: fixture.componentInstance, post, get };
}

it('prefills the creditor account and requires a reason and the confirmation', async () => {
  const { component, post } = await setup();
  component['choose'](component['data']()!.items[0]);
  expect(component['form'].getRawValue()).toEqual({
    accountId: 'new',
    reason: '',
    confirmed: false,
  });
  component['form'].patchValue({ reason: 'Canvi de banc' });
  await component['submit']();
  component['form'].patchValue({ reason: '   ', confirmed: true });
  await component['submit']();
  component['form'].patchValue({ accountId: 'old', reason: 'Canvi de banc' });
  await component['submit']();
  component['form'].patchValue({ accountId: 'foreign' });
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
});

it('retries with the same request and reloads after the change', async () => {
  const { component, post, get } = await setup();
  const changed = vi.fn();
  component.changed.subscribe(changed);
  component['choose'](component['data']()!.items[0]);
  component['form'].patchValue({ accountId: 'other', reason: ' Canvi de banc ', confirmed: true });
  post.mockRejectedValueOnce(
    new HttpErrorResponse({
      status: 400,
      error: { code: 'validation.failed', errors: { receipt: ['receipt.account.paid'] } },
    }),
  );
  await component['submit']();
  expect(component['error']()).toContain('cobraments o devolucions');
  expect(changed).not.toHaveBeenCalled();
  await component['submit']();
  expect(post).toHaveBeenCalledTimes(2);
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post).toHaveBeenCalledWith('/api/communities/a/receipts/ordinary/r1/accounts', {
    version: 0,
    accountId: 'other',
    reason: 'Canvi de banc',
    confirmed: true,
    requestId: expect.any(String),
  });
  expect(changed).toHaveBeenCalledTimes(1);
  expect(get).toHaveBeenCalledTimes(2);
  expect(component['selected']()).toBeNull();
});

it('never submits a blocked receipt and disables its action', async () => {
  const { component, post } = await setup();
  const items = [...document.querySelectorAll('[role=dialog] li')] as HTMLElement[];
  expect(items[1].textContent).toContain('Reservat en un lot SEPA');
  const buttons = [...items[1].querySelectorAll('button')] as HTMLButtonElement[];
  const action = buttons.find((b) => b.textContent?.includes('Regularitza'))!;
  expect(action.disabled || action.getAttribute('aria-disabled') === 'true').toBe(true);
  component['selected'].set(component['data']()!.items[1]);
  component['form'].setValue({ accountId: 'new', reason: 'Canvi', confirmed: true });
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
});

it('shows the original account and each change in the history', async () => {
  const { fixture, component, get } = await setup();
  await component['showHistory'](component['data']()!.items[0]);
  fixture.detectChanges();
  expect(get).toHaveBeenLastCalledWith('/api/communities/a/receipts/ordinary/r1/accounts');
  const text = document.body.textContent ?? '';
  expect(text).toContain('Emissió · Compte old');
  expect(text).toContain('Compte old → Compte new');
  expect(text).toContain('Canvi de banc');
});

it('asks for the creditor profile when none is configured', async () => {
  await setup(null);
  expect(document.body.textContent).toContain('Configura el creditor SEPA');
});
