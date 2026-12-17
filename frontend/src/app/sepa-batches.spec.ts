import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { SepaBatchDetail, SepaBatches, SepaBatchLine } from './sepa-batches';
import { SessionService } from './session.service';
import { openFormModal } from './shared/form-modal/form-modal.testing';

function line(index: number, overrides: Partial<SepaBatchLine> = {}): SepaBatchLine {
  return {
    id: `receipt-${index}`,
    property: `property-${index}`,
    kind: 'Assessment',
    propertyName: `${index}-1`,
    version: 1,
    payerName: `Persona ${index}`,
    mandateReference: `M-${index}`,
    maskedIban: '•••• 9022',
    amount: '10.00',
    released: false,
    changed: false,
    ...overrides,
  };
}

function batch(overrides: Partial<SepaBatchDetail> = {}): SepaBatchDetail {
  return {
    id: 'batch-1',
    state: 'Draft',
    version: 1,
    profileVersion: 1,
    creditorName: 'Comunitat fictícia',
    creditorIdentifier: 'ES37000A00000000',
    bankAccountName: 'Cobrament',
    maskedIban: '•••• 9033',
    from: '2027-02-01',
    to: '2027-02-28',
    collectionDate: '2027-03-10',
    itemCount: 2,
    total: '20.00',
    createdAt: '2027-03-01T09:30:00Z',
    cancellationReason: null,
    cancelledAt: null,
    items: [line(1), line(2)],
    profileChanged: false,
    ...overrides,
  };
}

async function setup(batchId = '', responses: Record<string, () => Promise<unknown>> = {}) {
  const get = vi.fn((url: string) => (responses[url] ?? (() => Promise.resolve([])))());
  const post = vi.fn((_url: string, _body: object): Promise<unknown> => Promise.resolve({}));
  TestBed.configureTestingModule({
    imports: [SepaBatches],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(SepaBatches);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('batchId', batchId);
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  const open = vi.fn();
  fixture.componentInstance.open.subscribe(open);
  const root = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };
  await settle();
  const button = (label: string) =>
    [...root.querySelectorAll<HTMLButtonElement>('button')].find((item) =>
      item.textContent!.includes(label),
    )!;
  return { root, fixture, get, post, settle, open, button };
}

const base = '/api/communities/community-a/sepa-batches';

function modalButton(label: string) {
  return [...openFormModal()!.querySelectorAll<HTMLButtonElement>('button')].find((button) =>
    button.textContent!.includes(label),
  )!;
}

it('lists the saved batches and opens one', async () => {
  const { root, get, open } = await setup('', {
    [base]: () =>
      Promise.resolve([
        batch(),
        { ...batch({ id: 'batch-0', state: 'Cancelled', version: 2 }), items: undefined },
      ]),
  });

  expect(get).toHaveBeenCalledExactlyOnceWith(base);
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows).toHaveLength(2);
  expect(rows[0]).toMatch(/10\/03\/2027.*01\/02\/2027 – 28\/02\/2027.*Esborrany.*2.*20,00\s€/s);
  expect(rows[0]).toMatch(/01\/03\/2027,? 10:30/);
  expect(rows[1]).toContain('Cancel·lat');

  root.querySelector<HTMLButtonElement>('tbody button')!.click();
  expect(open).toHaveBeenCalledExactlyOnceWith('batch-1');
});

it('explains that there are no saved batches yet', async () => {
  const { root } = await setup();
  expect(root.textContent).toContain('Encara no s’ha desat cap lot SEPA.');
});

it('shows the reviewed creditor, account and lines and warns about receipts that changed', async () => {
  const { root, get } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(batch({ items: [line(1), line(2, { changed: true })] })),
  });

  expect(get).toHaveBeenCalledExactlyOnceWith(`${base}/batch-1`);
  expect(root.textContent).toContain('Comunitat fictícia · ES37000A00000000');
  expect(root.textContent).toContain('Cobrament •••• 9033');
  expect(root.textContent).not.toContain('ProtectedIban');
  expect(root.textContent).toContain('Hi ha rebuts que han canviat');
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows[0]).toContain('Reservat');
  expect(rows[1]).toContain('Ha canviat');
  expect(root.textContent).not.toContain('El perfil creditor ha canviat');
});

it('warns when the creditor profile changed after saving a draft', async () => {
  const { root } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch({ profileChanged: true })),
  });

  expect(root.textContent).toContain('El perfil creditor ha canviat des que es va desar el lot');
  expect(root.textContent).not.toContain('Hi ha rebuts que han canviat');
});

it('reports a batch that does not exist or belongs to another community', async () => {
  const { root } = await setup('missing', {
    [`${base}/missing`]: () => Promise.reject(new HttpErrorResponse({ status: 404 })),
  });
  expect(root.querySelector('[role="alert"]')!.textContent).toContain(
    'No s’ha trobat el lot SEPA.',
  );
});

it('cancels a draft with a reason and shows the released receipts', async () => {
  const { root, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch()),
  });
  post.mockResolvedValueOnce(
    batch({
      state: 'Cancelled',
      version: 2,
      cancellationReason: 'Error de dates',
      cancelledAt: '2027-03-01T10:00:00Z',
      items: [line(1, { released: true }), line(2, { released: true })],
    }),
  );

  button('Cancel·la l’esborrany').click();
  await settle();
  expect(openFormModal()!.textContent).toContain('2 ordres · 20,00 €');
  expect(modalButton('Cancel·la l’esborrany').disabled).toBe(true);
  const reason = openFormModal()!.querySelector<HTMLTextAreaElement>('#sepa-batch-cancel-reason')!;
  reason.value = '  Error de dates  ';
  reason.dispatchEvent(new Event('input'));
  await settle();
  modalButton('Cancel·la l’esborrany').click();
  await settle();

  expect(post).toHaveBeenCalledExactlyOnceWith(`${base}/batch-1/cancellations`, {
    version: 1,
    reason: 'Error de dates',
  });
  expect(openFormModal()).toBeNull();
  expect(root.textContent).toContain('S’ha cancel·lat l’esborrany');
  expect(root.textContent).toContain('Error de dates');
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows.every((row) => row.includes('Alliberat'))).toBe(true);
  expect(button('Cancel·la l’esborrany')).toBeUndefined();
});

it('reloads the batch when someone else changed it before cancelling', async () => {
  const { root, get, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch()),
  });
  post.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
  button('Cancel·la l’esborrany').click();
  await settle();
  const reason = openFormModal()!.querySelector<HTMLTextAreaElement>('#sepa-batch-cancel-reason')!;
  reason.value = 'Duplicat';
  reason.dispatchEvent(new Event('input'));
  await settle();
  modalButton('Cancel·la l’esborrany').click();
  await settle();

  expect(openFormModal()).toBeNull();
  expect(get).toHaveBeenCalledTimes(2);
  expect(root.textContent).toContain('El lot ha canviat mentre el revisaves');
});

it('requires verification and sends the reviewed concepts before enabling download', async () => {
  const concepts = ['Derrama pati 1-1', 'Derrama pati 2-1'];
  const items = concepts.map((concept, i) => line(i + 1, { concept }));
  const { root, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch({ items })),
  });
  post.mockResolvedValueOnce(batch({ state: 'Generated', version: 2, items, sha256: 'abcd' }));
  button('Genera').click();
  expect(post).not.toHaveBeenCalled();
  root.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
  await settle();
  button('Genera').click();
  await settle();
  expect(post).toHaveBeenCalledExactlyOnceWith(`${base}/batch-1/generation`, {
    version: 1,
    mandatesVerified: true,
    concepts,
  });
  expect(root.textContent).toContain('abcd');
  expect(button('Descarrega')).toBeDefined();
});
