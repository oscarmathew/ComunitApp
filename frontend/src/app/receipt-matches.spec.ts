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
};

async function setup(get: ReturnType<typeof vi.fn>) {
  TestBed.configureTestingModule({
    imports: [ReceiptMatches],
    providers: [{ provide: SessionService, useValue: { get } }],
  });
  const fixture = TestBed.createComponent(ReceiptMatches);
  fixture.componentRef.setInput('endpoint', '/one');
  await fixture.whenStable();
  return { fixture, root: fixture.nativeElement as HTMLElement };
}

it('shows exact euros and keeps the filter across pages', async () => {
  const get = vi.fn().mockResolvedValue({ items: [candidate], page: 1, hasNext: true });
  const { fixture, root } = await setup(get);
  expect(root.textContent).toContain('Façana');
  expect(root.textContent).toContain('110,00 €');
  const input = root.querySelector('input')!;
  input.value = 'A & B';
  input.dispatchEvent(new Event('input'));
  root.querySelector('button')!.click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith('/one/candidates?page=1&search=A%20%26%20B');
  get.mockResolvedValue({ items: [], page: 2, hasNext: false });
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
  resolve({ items: [candidate], page: 1, hasNext: false });
  await fixture.whenStable();
  expect(root.querySelector('[role=alert]')).toBeTruthy();
  expect(root.textContent).not.toContain('Façana');
});
