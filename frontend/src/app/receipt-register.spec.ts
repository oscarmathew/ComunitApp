import { TestBed } from '@angular/core/testing';
import { ReceiptRegister } from './receipt-register';
import { SessionService } from './session.service';

async function setup(count = 25) {
  const report = {
    count,
    page: 1,
    pageSize: 20,
    hasNext: true,
    asOf: '2026-12-14',
    issued: '200.00',
    paid: '100.01',
    remaining: '99.99',
    overdue: '99.99',
    returned: '99.99',
    items: [
      {
        id: 'receipt-a',
        property: 'home',
        kind: 'Ordinary',
        propertyName: '1-1',
        payerName: 'Prova',
        dueDate: '2026-12-01',
        amount: '110.00',
        remaining: '9.99',
        overdue: true,
        returned: true,
      },
    ],
  };
  const get = vi.fn(async (url: string): Promise<unknown> =>
    url.endsWith('history') ? [] : report,
  );
  const download = vi.fn(async (_url: string) => {
    throw new Error('Offline');
  });
  TestBed.configureTestingModule({
    imports: [ReceiptRegister],
    providers: [{ provide: SessionService, useValue: { get, download } }],
  });
  const fixture = TestBed.createComponent(ReceiptRegister);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  return { root, fixture, get, download, component: fixture.componentInstance };
}

it('keeps global totals separate from the page and loads history by kind, property and receipt', async () => {
  const { root, fixture, get } = await setup();
  expect(root.textContent).toContain('99,99 €');
  expect(root.textContent).toContain('9,99 €');
  expect(root.textContent).toContain('100,01 €');
  root.querySelector<HTMLButtonElement>('[aria-label="Veure rebut"]')!.click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/receipts/Ordinary/home/receipt-a/history',
  );
});

it('applies the same filters and order to all pages and the full export', async () => {
  const { component, fixture, get, download } = await setup();
  const form = component['filters'];
  form.patchValue({
    search: ' A & B ',
    kind: 'Ordinary',
    status: 'partial',
    from: '2026-03-01',
    to: '2026-01-31',
  });
  form.markAsDirty();
  component['apply']();
  await component['download']();
  expect(get).toHaveBeenCalledTimes(1);
  expect(download).not.toHaveBeenCalled();
  form.patchValue({ to: '2026-03-31' });
  component['apply']();
  await fixture.whenStable();
  component['sort']('remaining', false);
  await component['load'](2);
  const path = '/api/communities/community-a/receipts';
  const query =
    '?search=A+%26+B&kind=Ordinary&status=partial&from=2026-03-01&to=2026-03-31&sortBy=remaining&descending=false';
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining(path + query + '&page=2&'));
  await component['download']();
  expect(download).toHaveBeenCalledExactlyOnceWith(path + '/export' + query);
  expect(component['error']()).toBeTruthy();
});

it('blocks partial exports above the limit', async () => {
  const { component, download } = await setup(5001);
  await component['download']();
  expect(download).not.toHaveBeenCalled();
});

it('opens the SEPA preview, renders the blockers and clears results when filters change', async () => {
  const { root, fixture, get } = await setup();
  const preview = {
    readyCount: 0,
    blockedCount: 1,
    total: '0.00',
    items: [
      {
        id: 'receipt-a',
        property: 'home',
        kind: 'Ordinary',
        propertyName: '1-1',
        payerName: 'Prova',
        dueDate: '2026-12-01',
        amount: '9.99',
        blocker: 'missing',
      },
    ],
  };
  get.mockImplementation(async (url: string) =>
    url.endsWith('/sepa-settings') ? { version: 0 } : preview,
  );
  const button = Array.from(root.querySelectorAll('button')).find(
    (item) => item.textContent?.trim() === 'Prepara un lot SEPA',
  );
  button!.click();
  await fixture.whenStable();

  const element = root.querySelector('app-sepa-batch-preview')!;
  const fill = (id: string, value: string) => {
    const field = element.querySelector<HTMLInputElement>(id)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  };
  fill('#sepa-batch-creditor', 'ES37000A00000000');
  fill('#sepa-batch-from', '2026-12-01');
  fill('#sepa-batch-to', '2026-12-31');
  fill('#sepa-batch-date', '2027-01-01');
  await fixture.whenStable();
  element.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
  await fixture.whenStable();

  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/sepa-batches/preview?creditorIdentifier=ES37000A00000000&from=2026-12-01&to=2026-12-31&collectionDate=2027-01-01',
  );
  expect(element.textContent).toContain('Sense mandat vigent');
  expect(element.textContent).toContain('9,99 €');
  fill('#sepa-batch-date', '2027-01-02');
  await fixture.whenStable();
  expect(element.textContent).not.toContain('Sense mandat vigent');
});
