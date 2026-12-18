import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { OtherIncomes } from './other-incomes';
import { SessionService } from './session.service';

const review = { available: '50.00', revision: 1, duplicate: false, history: [] };
async function setup(data: object = review) {
  const get = vi.fn().mockResolvedValue(data);
  const post = vi.fn().mockResolvedValue({});
  await TestBed.configureTestingModule({
    imports: [OtherIncomes],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(OtherIncomes);
  fixture.componentRef.setInput('endpoint', '/income-a');
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  const fill = async (id: string, value: string) => {
    const input = root.querySelector<HTMLInputElement>('#' + id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await settle();
  };
  const check = async (id: string) => {
    root.querySelector<HTMLInputElement>('#' + id)!.click();
    await settle();
  };
  const button = (text: string) =>
    [...root.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
      b.textContent!.includes(text),
    )!;
  return { fixture, root, get, post, settle, fill, check, button };
}

it('classifies only a reviewed positive amount and reuses the request ID after a network error', async () => {
  const { root, post, fill, check, settle, button } = await setup();
  const save = button('Classifica com a altre ingrés');
  expect(save.disabled).toBe(true);
  await fill('income-reason', 'Sobrant fictici');
  await check('income-confirmed');
  await fill('income-amount', '50,001');
  expect(save.disabled).toBe(true);
  await fill('income-amount', '50,01');
  expect(save.disabled).toBe(true);
  await fill('income-amount', '50,00');
  post.mockRejectedValueOnce(new HttpErrorResponse({ status: 0 }));
  save.click();
  await settle();
  expect(root.textContent).toContain('No s’ha pogut desar');
  const first = post.mock.calls[0][1];
  expect(first).toMatchObject({
    amount: '50.00',
    available: '50.00',
    revision: 1,
    reason: 'Sobrant fictici',
    confirmed: true,
  });
  save.click();
  await settle();
  expect(post.mock.calls[1][1].requestId).toBe(first.requestId);
});

it('requires duplicate confirmation and refreshes the shared balance', async () => {
  const { get, post, fill, check, settle, button } = await setup({ ...review, duplicate: true });
  await fill('income-reason', 'Revisat');
  await check('income-confirmed');
  const save = button('Classifica com a altre ingrés');
  expect(save.disabled).toBe(true);
  await check('income-duplicate');
  get.mockResolvedValue({ ...review, available: '0.00', revision: 2 });
  save.click();
  await settle();
  expect(post.mock.calls[0][1].acknowledgeDuplicate).toBe(true);
  expect(button('Classifica com a altre ingrés')).toBeUndefined();
});

it('reverses with a new reason and keeps the original history visible', async () => {
  const entry = {
    id: 'one',
    amount: '50.00',
    reason: 'Original',
    reversal: null,
    recordedAt: '2027-03-05T10:00:00Z',
  };
  const { root, get, post, fill, check, settle, button } = await setup({
    ...review,
    available: '0.00',
    history: [entry],
  });
  button('Anul·la la classificació').click();
  await settle();
  await fill('income-reason', 'Rectificació');
  await check('income-confirmed');
  get.mockResolvedValue({
    ...review,
    revision: 3,
    history: [{ ...entry, reversal: 'Rectificació' }],
  });
  button('Confirma l’anul·lació').click();
  await settle();
  expect(post).toHaveBeenCalledWith('/income-a/one/reversals', { reason: 'Rectificació' });
  expect(root.textContent).toContain('Original');
  expect(root.textContent).toContain('Anul·lat · Rectificació');
});

it('discards a late response from the previous movement', async () => {
  const { fixture, root, get, settle } = await setup();
  let resolve!: (value: object) => void;
  get
    .mockImplementationOnce(() => new Promise((r) => (resolve = r)))
    .mockResolvedValueOnce({ ...review, available: '10.00' });
  fixture.componentRef.setInput('endpoint', '/income-old');
  fixture.detectChanges();
  fixture.componentRef.setInput('endpoint', '/income-new');
  fixture.detectChanges();
  await settle();
  resolve({ ...review, available: '999.00' });
  await settle();
  expect(root.textContent).toContain('10,00');
  expect(root.textContent).not.toContain('999,00');
});
