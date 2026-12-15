import { TestBed } from '@angular/core/testing';
import { OrdinaryChanges } from './ordinary-changes';
import { SessionService } from './session.service';

async function setup(cancelled = false, blocked = false) {
  const post = vi.fn().mockResolvedValue(3);
  const get = vi.fn().mockResolvedValue({
    version: 2,
    cancelled,
    blocked,
    ownershipId: 'old',
    payerName: 'Original',
    dueDate: '2027-03-05',
    amount: '100.00',
    propertyName: '1-1',
    history: [],
    options: ['old', 'next'].map((id) => ({ id, name: id, from: '2027-03-01', to: null })),
  });
  await TestBed.configureTestingModule({
    imports: [OrdinaryChanges],
    providers: [{ provide: SessionService, useValue: { post, get } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(OrdinaryChanges);
  fixture.componentRef.setInput('communityId', 'a');
  fixture.componentRef.setInput('receiptId', 'b');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  fixture.detectChanges();
  await fixture.whenStable();
  const component = fixture.componentInstance;
  return { component, post };
}

it('requires a new eligible payer and a reason and retries the same request', async () => {
  const { component, post } = await setup();
  component['choose']('Correct');
  for (const ownershipId of ['', 'old', 'other']) {
    component['form'].setValue({ ownershipId, reason: 'Venda' });
    await component['submit']();
  }
  component['form'].setValue({ ownershipId: 'next', reason: '  ' });
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
  component['form'].patchValue({ reason: ' Venda ' });
  post.mockRejectedValueOnce(new Error());
  await component['submit']();
  await component['submit']();
  expect(post).toHaveBeenCalledTimes(2);
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post).toHaveBeenCalledWith('/api/communities/a/receipts/ordinary/b/changes', {
    action: 'Correct',
    version: 2,
    ownershipId: 'next',
    reason: 'Venda',
    requestId: expect.any(String),
  });
});

it.each([
  [false, true, 0],
  [true, false, 0],
  [false, false, 1],
] as const)(
  'checks cancellation when cancelled=%s and blocked=%s',
  async (cancelled, blocked, count) => {
    const { component, post } = await setup(cancelled, blocked);
    component['choose']('Cancel');
    component['form'].patchValue({ reason: 'Errada' });
    await component['submit']();
    expect(post).toHaveBeenCalledTimes(count);
    if (count) expect(post.mock.calls[0][1].ownershipId).toBeNull();
  },
);

it('requires an explicit payer to reissue a cancelled receipt', async () => {
  const { component, post } = await setup(true);
  component['choose']('Reissue');
  component['form'].patchValue({ reason: 'Acord' });
  await component['submit']();
  expect(post).not.toHaveBeenCalled();
  component['form'].patchValue({ ownershipId: 'old' });
  await component['submit']();
  expect(post).toHaveBeenCalledTimes(1);
});
