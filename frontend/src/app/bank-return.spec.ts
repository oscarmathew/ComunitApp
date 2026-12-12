import { TestBed } from '@angular/core/testing';
import { BankReturn } from './bank-return';
import { SessionService } from './session.service';

const payment = {
  allocation: 'allocation',
  propertyName: '1-1',
  payerName: 'Prova',
  reference: 'Façana',
  paidOn: '2026-01-03',
  dueDate: '2026-01-01',
  description: 'Transferència',
};
const review = {
  options: [payment],
  fees: [{ id: 'fee', amount: '3.50', description: 'Comissió', date: '2026-01-04' }],
  duplicate: false,
  history: [],
  moreOptions: false,
  moreFees: false,
};

async function setup(data: object) {
  const post = vi.fn().mockResolvedValue('done');
  const get = vi.fn().mockResolvedValue(data);
  TestBed.configureTestingModule({
    imports: [BankReturn],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(BankReturn);
  fixture.componentRef.setInput('endpoint', '/row/returns');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const choose = async (id: string) => {
    const select = root.querySelector<HTMLSelectElement>(id)!;
    select.selectedIndex = 1;
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
  };
  const fill = async (value: string) => {
    const reason = root.querySelector<HTMLInputElement>('#return-reason')!;
    reason.value = value;
    reason.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  const click = async (text: string) => {
    Array.from(root.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === text)!
      .click();
    await fixture.whenStable();
  };
  return { root, post, get, fixture, choose, fill, click };
}

it('links an existing fee only on confirmation and requires a reason', async () => {
  const { choose, fill, click, post } = await setup(review);
  await choose('#return-payment');
  await choose('#return-fee');
  await fill('   ');
  await click('Confirma la devolució');
  expect(post).not.toHaveBeenCalled();
  await fill('Retorn');
  await click('Confirma la devolució');
  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/row/returns',
    expect.objectContaining({
      allocation: 'allocation',
      fee: 'fee',
      reason: 'Retorn',
      acknowledgeDuplicate: false,
    }),
  );
});

it('blocks duplicate debits and forgets the selection when changing statement', async () => {
  const { choose, fill, click, post, fixture, root } = await setup({ ...review, duplicate: true });
  await choose('#return-payment');
  await fill('Retorn');
  await click('Confirma la devolució');
  expect(post).not.toHaveBeenCalled();
  fixture.componentRef.setInput('endpoint', '/other/returns');
  await fixture.whenStable();
  expect(root.querySelector('#return-reason')).toBeNull();
});

it('requires explicit cancellation of the recorded return', async () => {
  const { click, fill, post, root } = await setup({
    ...review,
    history: [{ ...payment, id: 'saved', reason: 'Retorn' }],
  });
  expect(root.querySelector('#return-payment')).toBeNull();
  await click('Anul·la la devolució');
  expect(post).not.toHaveBeenCalled();
  await fill('Error');
  await click('Confirma l’anul·lació');
  expect(post).toHaveBeenCalledExactlyOnceWith('/row/returns/saved/cancellations', {
    reason: 'Error',
  });
});
