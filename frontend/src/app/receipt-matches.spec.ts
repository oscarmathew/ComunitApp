import { TestBed } from '@angular/core/testing';
import { ReceiptMatches } from './receipt-matches';
import { SessionService } from './session.service';

const candidate = {
  propertyName: '1-1',
  payerName: 'Persona fictícia',
  id: 'a',
  propertyId: 'home',
  kind: 'Assessment',
  reference: 'Façana',
  dueDate: '2027-03-01',
  amount: '110.00',
  remaining: '110.00',
  version: 1,
};

async function setup(get: ReturnType<typeof vi.fn>, post = vi.fn(), outgoing = false) {
  TestBed.configureTestingModule({
    imports: [ReceiptMatches],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(ReceiptMatches);
  fixture.componentRef.setInput('outgoing', outgoing);
  fixture.componentRef.setInput('endpoint', '/one');
  await fixture.whenStable();
  return { fixture, root: fixture.nativeElement as HTMLElement };
}

it('shows exact euros and keeps the filter across pages', async () => {
  const get = vi.fn().mockResolvedValue({
    history: [],
    available: '150.00',
    revision: 0,
    items: [candidate],
    page: 1,
    hasNext: true,
  });
  const { fixture, root } = await setup(get);
  expect(root.textContent).toContain('Façana');
  expect(root.textContent).toContain('110,00 €');
  const input = root.querySelector('input')!;
  input.value = 'A & B';
  input.dispatchEvent(new Event('input'));
  root.querySelector('button')!.click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith('/one/candidates?page=1&search=A%20%26%20B');
  get.mockResolvedValue({
    history: [],
    available: '150.00',
    revision: 0,
    items: [],
    page: 2,
    hasNext: false,
  });
  Array.from(root.querySelectorAll('button'))
    .find((b) => b.textContent?.trim() === 'Següent')!
    .click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith('/one/candidates?page=2&search=A%20%26%20B');
  expect(root.textContent).toContain('Cap rebut');
});

it('discards late results after switching community and surfaces failed reads', async () => {
  let resolve!: (value: unknown) => void;
  const late = new Promise<unknown>((done) => (resolve = done));
  const get = vi.fn().mockReturnValueOnce(late).mockRejectedValueOnce(new Error());
  const { fixture, root } = await setup(get);
  fixture.componentRef.setInput('endpoint', '/two');
  await fixture.whenStable();
  resolve({
    history: [],
    available: '150.00',
    revision: 0,
    items: [candidate],
    page: 1,
    hasNext: false,
  });
  await fixture.whenStable();
  expect(root.querySelector('[role=alert]')).toBeTruthy();
  expect(root.textContent).not.toContain('Façana');
});

it('splits a credit, rejects excess precision and only posts after confirmation', async () => {
  const post = vi.fn().mockResolvedValue('ok');
  const get = vi.fn().mockResolvedValue({
    history: [],
    available: '150.00',
    revision: 0,
    items: [candidate, { ...candidate, id: 'b', propertyName: '2-1' }],
    page: 1,
    hasNext: false,
  });
  const { fixture, root } = await setup(get, post);
  const buttons = (text: string) =>
    Array.from(root.querySelectorAll('button')).filter((b) => b.textContent?.trim() === text);
  buttons('Afegeix al repartiment')[0].click();
  await fixture.whenStable();
  buttons('Afegeix al repartiment')[1].click();
  await fixture.whenStable();
  const amount = root.querySelector<HTMLInputElement>('#allocation-1')!;
  expect(amount.value).toBe('40,00');
  for (const value of ['40,01', '39.999', '0', '-1']) {
    amount.value = value;
    amount.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(root.querySelector('[role=alert]')).toBeTruthy();
  }
  expect(post).not.toHaveBeenCalled();
  amount.value = '39,99';
  amount.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  expect(root.textContent).toContain('0,01 €');
  buttons('Confirma el cobrament')[0].click();
  await fixture.whenStable();
  expect(post).toHaveBeenCalledWith(
    '/one',
    expect.objectContaining({
      lines: [
        expect.objectContaining({ id: 'a', amount: '110.00' }),
        expect.objectContaining({ id: 'b', amount: '39.99' }),
      ],
    }),
  );
});

it('assigns a debit across two expenses with an exact partial amount', async () => {
  const post = vi.fn().mockResolvedValue('ok');
  const expense = {
    id: 'a',
    description: 'Llum',
    date: '2026-12-01',
    category: 'Serveis',
    remaining: '10.00',
  };
  const get = vi.fn().mockResolvedValue({
    history: [],
    available: '12.03',
    revision: 3,
    duplicate: false,
    options: {
      items: [expense, { ...expense, id: 'b', description: 'Aigua' }],
      page: 1,
      hasNext: false,
    },
  });
  const { fixture, root } = await setup(get, post, true);
  expect(get).toHaveBeenCalledWith('/one?page=1&search=');
  const buttons = (text: string) =>
    Array.from(root.querySelectorAll('button')).filter((b) => b.textContent?.trim() === text);
  for (const index of [0, 1]) {
    buttons('Afegeix al repartiment')[index].click();
    await fixture.whenStable();
  }
  expect(root.querySelector<HTMLInputElement>('#allocation-1')?.value).toBe('2,03');
  expect(post).not.toHaveBeenCalled();
  buttons('Confirma el pagament')[0].click();
  await fixture.whenStable();
  expect(post).toHaveBeenCalledWith(
    '/one',
    expect.objectContaining({
      revision: 3,
      lines: [
        { expense: 'a', amount: '10.00', remaining: '10.00' },
        { expense: 'b', amount: '2.03', remaining: '10.00' },
      ],
    }),
  );
});
