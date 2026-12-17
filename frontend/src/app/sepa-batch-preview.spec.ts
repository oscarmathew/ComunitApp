import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { AppNavigation } from './app-navigation';
import { SepaBatchPreview } from './sepa-batch-preview';
import { SepaSettingsState } from './sepa-settings';
import { SessionService } from './session.service';
import { openFormModal } from './shared/form-modal/form-modal.testing';

interface Deferred {
  url: string;
  resolve: (value: unknown) => void;
  reject: (error: unknown) => void;
}

function row(index: number, propertyName = `${index}-1`) {
  return {
    id: `receipt-${index}`,
    property: `property-${index}`,
    kind: 'Assessment',
    propertyName,
    payerName: `Persona ${index}`,
    dueDate: '2027-02-10',
    amount: '1.00',
    mandateReference: `M-${index}`,
    maskedIban: '•••• 9022',
    blocker: null as string | null,
    returnId: null as string | null,
    returnReason: null as string | null,
    issuedAmount: null as string | null,
  };
}

function preview(items: ReturnType<typeof row>[]) {
  return { readyCount: items.length, blockedCount: 0, total: `${items.length}.00`, items };
}

const unconfigured: SepaSettingsState = {
  version: 0,
  bankAccountId: null,
  bankAccountName: null,
  creditorName: null,
  creditorIdentifier: null,
  presenterName: null,
  presenterIdentifier: null,
  maskedIban: null,
  updatedBy: null,
  updatedAt: null,
};

function configured(creditorIdentifier: string, creditorName: string): SepaSettingsState {
  return {
    ...unconfigured,
    version: 2,
    bankAccountId: 'account-1',
    bankAccountName: 'Compte de cobrament',
    creditorName,
    creditorIdentifier,
    maskedIban: '•••• 4321',
  };
}

async function setup(
  profile: (url: string) => Promise<SepaSettingsState> = () => Promise.resolve(unconfigured),
) {
  const pending: Deferred[] = [];
  const get = vi.fn(
    (url: string) =>
      new Promise((resolve, reject) => {
        pending.push({ url, resolve, reject });
      }),
  );
  const settings = vi.fn(profile);
  const open = vi.fn();
  const post = vi.fn((_url: string, _body: object): Promise<unknown> => Promise.resolve({}));
  TestBed.configureTestingModule({
    imports: [SepaBatchPreview],
    providers: [
      {
        provide: SessionService,
        useValue: {
          get: (url: string) => (url.endsWith('/sepa-settings') ? settings(url) : get(url)),
          post,
        },
      },
      { provide: AppNavigation, useValue: { open } },
    ],
  });
  const fixture = TestBed.createComponent(SepaBatchPreview);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };
  const fill = async (values: Partial<Record<string, string>> = {}) => {
    const all = {
      '#sepa-batch-creditor': 'es37000a00000000',
      '#sepa-batch-from': '2027-02-01',
      '#sepa-batch-to': '2027-02-28',
      '#sepa-batch-date': '2027-03-01',
      ...values,
    };
    for (const [id, value] of Object.entries(all)) {
      const field = root.querySelector<HTMLInputElement>(id)!;
      field.value = value!;
      field.dispatchEvent(new Event('input'));
    }
    await fixture.whenStable();
  };
  const submit = async () => {
    root.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await fixture.whenStable();
  };
  const switchTo = async (community: string) => {
    fixture.componentRef.setInput('communityId', community);
    await fixture.whenStable();
  };
  return { root, fixture, get, pending, settle, fill, submit, switchTo, settings, open, post };
}

it('prefills the configured creditor without overwriting a manual entry', async () => {
  const { root, settle, settings } = await setup((url) =>
    Promise.resolve(configured('ES37000A00000000', `Creditor ${url.split('/')[3]}`)),
  );
  await settle();
  expect(settings).toHaveBeenCalledExactlyOnceWith('/api/communities/community-a/sepa-settings');
  const creditor = root.querySelector<HTMLInputElement>('#sepa-batch-creditor')!;
  expect(creditor.value).toBe('ES37000A00000000');
  expect(root.textContent).toContain('Creditor community-a');
  expect(root.textContent).toContain('Compte de cobrament •••• 4321');
  expect(root.textContent).not.toContain('Falta configurar');

  creditor.value = 'ES12000B00000000';
  creditor.dispatchEvent(new Event('input'));
  await settle();
  expect(creditor.value).toBe('ES12000B00000000');
});

it('offers to configure the creditor and keeps manual entry when the profile is missing', async () => {
  const { root, settle, open, fill, submit, get } = await setup();
  await settle();
  expect(root.textContent).toContain('Falta configurar el creditor SEPA');
  expect(root.querySelector<HTMLInputElement>('#sepa-batch-creditor')!.value).toBe('');
  [...root.querySelectorAll<HTMLButtonElement>('button')]
    .find((button) => button.textContent!.includes('Configura el creditor'))!
    .click();
  expect(open).toHaveBeenCalledExactlyOnceWith('settings', 'community-a', 'sepa');

  await fill();
  await submit();
  expect(get).toHaveBeenCalledOnce();
});

it('ignores a late profile from the previous community', async () => {
  const profiles: { url: string; resolve: (value: SepaSettingsState) => void }[] = [];
  const { root, settle, switchTo } = await setup(
    (url) => new Promise((resolve) => profiles.push({ url, resolve })),
  );
  await switchTo('community-b');
  profiles[1].resolve(configured('ES37000A00000000', 'Creditor B'));
  await settle();
  profiles[0].resolve(configured('ES12000B00000000', 'Creditor A'));
  await settle();
  expect(root.querySelector<HTMLInputElement>('#sepa-batch-creditor')!.value).toBe(
    'ES37000A00000000',
  );
  expect(root.textContent).toContain('Creditor B');
  expect(root.textContent).not.toContain('Creditor A');
});

it('ignores a pending response after the community changes and resets the filters', async () => {
  const { root, get, pending, settle, fill, submit, switchTo } = await setup();
  await fill();
  await submit();
  expect(get).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/sepa-batches/preview?creditorIdentifier=ES37000A00000000&from=2027-02-01&to=2027-02-28&collectionDate=2027-03-01',
  );
  expect(root.querySelector('fieldset')!.disabled).toBe(true);

  await switchTo('community-b');
  expect(root.querySelector('fieldset')!.disabled).toBe(false);
  expect(root.querySelector<HTMLInputElement>('#sepa-batch-creditor')!.value).toBe('');
  pending[0].resolve(preview([row(1, 'Comunitat anterior')]));
  await settle();
  expect(root.textContent).not.toContain('Comunitat anterior');
  expect(root.querySelector('[role="status"]')?.textContent ?? '').not.toContain('Comprovant');
});

for (const order of ['new first', 'old first'] as const) {
  it(`keeps the newer community preview when the older response arrives late (${order})`, async () => {
    const { root, pending, settle, fill, submit, switchTo } = await setup();
    await fill();
    await submit();
    await switchTo('community-b');
    await fill();
    await submit();
    expect(pending.map((request) => request.url.split('/')[3])).toEqual([
      'community-a',
      'community-b',
    ]);

    const [older, newer] = pending;
    const resolveOlder = () => older.resolve(preview([row(1, 'Comunitat A')]));
    const resolveNewer = () => newer.resolve(preview([row(2, 'Comunitat B')]));
    if (order === 'new first') {
      resolveNewer();
      await settle();
      resolveOlder();
    } else {
      resolveOlder();
      await settle();
      expect(root.textContent).not.toContain('Comunitat A');
      expect(root.querySelector('fieldset')!.disabled).toBe(true);
      resolveNewer();
    }
    await settle();
    expect(root.textContent).toContain('Comunitat B');
    expect(root.textContent).not.toContain('Comunitat A');
    expect(root.querySelector('fieldset')!.disabled).toBe(false);
  });
}

it('shows the server error and clears it when the retry succeeds', async () => {
  const { root, get, pending, settle, fill, submit } = await setup();
  await fill();
  await submit();
  pending[0].reject(
    new HttpErrorResponse({
      status: 400,
      error: { code: 'validation.failed', errors: { dates: ['sepa.batch.tooMany'] } },
    }),
  );
  await settle();
  expect(root.querySelector('[role="alert"]')!.textContent).toContain('fins a 5.000 rebuts');
  expect(root.querySelector('fieldset')!.disabled).toBe(false);

  await submit();
  expect(get).toHaveBeenCalledTimes(2);
  expect(root.querySelector('[role="alert"]')).toBeNull();
  pending[1].resolve(preview([row(1)]));
  await settle();
  expect(root.querySelector('[role="alert"]')).toBeNull();
  expect(root.textContent).toContain('M-1');
});

it('rejects an inconsistent period locally without calling the server', async () => {
  const { root, get, fill, submit } = await setup();
  await fill({ '#sepa-batch-to': '2027-03-02' });
  await submit();
  expect(get).not.toHaveBeenCalled();
  expect(root.querySelector('[role="alert"]')!.textContent).toContain('Revisa el període');
});

it('pages the preview on the client and goes back to the first page when the size changes', async () => {
  const { root, pending, settle, fill, submit } = await setup();
  await fill();
  await submit();
  pending[0].resolve(preview(Array.from({ length: 30 }, (_, index) => row(index + 1))));
  await settle();
  const rows = () => [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  const button = (label: string) =>
    [...root.querySelectorAll<HTMLButtonElement>('app-table-pager button')].find((item) =>
      item.textContent!.includes(label),
    )!;

  expect(rows()).toHaveLength(25);
  expect(rows()[0]).toContain('M-1');
  expect(rows()[24]).toContain('M-25');
  expect(root.textContent).toContain('Amb mandat vigent 30');

  button('Següent').click();
  await settle();
  expect(rows()).toHaveLength(5);
  expect(rows()[0]).toContain('M-26');
  expect(rows()[4]).toContain('M-30');

  const size = root.querySelector<HTMLSelectElement>('app-table-pager select')!;
  size.value = '10';
  size.dispatchEvent(new Event('change'));
  await settle();
  expect(rows()).toHaveLength(10);
  expect(rows()[0]).toContain('M-1');
  expect(rows()[9]).toContain('M-10');
});

function returned(index: number) {
  return {
    ...row(index, 'Retornat'),
    blocker: 'returned',
    returnId: `return-${index}`,
    returnReason: 'Compte cancel·lat',
  };
}

async function openReturned() {
  const context = await setup();
  await context.fill();
  await context.submit();
  context.pending[0].resolve({
    readyCount: 1,
    blockedCount: 1,
    total: '1.00',
    items: [row(1), returned(2)],
  });
  await context.settle();
  const action = () =>
    [...context.root.querySelectorAll<HTMLButtonElement>('tbody button')].find((button) =>
      button.textContent!.includes('Es pot tornar a cobrar'),
    );
  return { ...context, action };
}

function modalButton(label: string) {
  return [...openFormModal()!.querySelectorAll<HTMLButtonElement>('button')].find((button) =>
    button.textContent!.includes(label),
  )!;
}

async function writeNote(settle: () => Promise<void>, value: string) {
  const note = openFormModal()!.querySelector<HTMLTextAreaElement>('#sepa-recollection-note')!;
  note.value = value;
  note.dispatchEvent(new Event('input'));
  await settle();
}

it('blocks a returned receipt until an administrator allows it again with a note', async () => {
  const { root, get, pending, post, settle, action } = await openReturned();
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows[0]).not.toContain('Retornat, pendent de revisar');
  expect(rows[1]).toContain('Retornat, pendent de revisar');
  expect(rows[1]).toContain('Compte cancel·lat');
  expect(rows[1]).not.toContain('M-2');
  expect(root.textContent).toContain('Bloquejats 1');

  action()!.click();
  await settle();
  expect(openFormModal()!.textContent).toContain('Retornat · Persona 2');
  expect(modalButton('Permet tornar a cobrar').disabled).toBe(true);
  await writeNote(settle, '   ');
  expect(modalButton('Permet tornar a cobrar').disabled).toBe(true);
  await writeNote(settle, '  El banc confirma el compte nou  ');
  modalButton('Permet tornar a cobrar').click();
  await settle();

  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/bank-returns/return-2/recollection',
    { note: 'El banc confirma el compte nou' },
  );
  expect(get).toHaveBeenCalledTimes(2);
  expect(get.mock.calls[1][0]).toBe(get.mock.calls[0][0]);
  pending[1].resolve(preview([row(1), row(2, 'Retornat')]));
  await settle();
  expect(openFormModal()).toBeNull();
  expect(root.textContent).not.toContain('Retornat, pendent de revisar');
  expect(root.textContent).toContain('M-2');
});

it('keeps the review open with the server message when the approval fails', async () => {
  const { get, post, settle, action } = await openReturned();
  post.mockRejectedValueOnce(
    new HttpErrorResponse({ status: 409, error: { code: 'resource.conflict' } }),
  );
  action()!.click();
  await settle();
  await writeNote(settle, 'Revisat amb el banc');
  modalButton('Permet tornar a cobrar').click();
  await settle();

  expect(openFormModal()!.querySelector('[role="alert"]')!.textContent!.trim()).not.toBe('');
  expect(get).toHaveBeenCalledOnce();
  modalButton('Cancel·la').click();
  await settle();
  expect(openFormModal()).toBeNull();
});

it('marks a receipt already reserved by a saved batch without offering a recollection', async () => {
  const { root, pending, settle, fill, submit } = await setup();
  await fill();
  await submit();
  pending[0].resolve({
    readyCount: 1,
    blockedCount: 1,
    total: '1.00',
    items: [row(1), { ...row(2), blocker: 'reserved', reservedBatch: 'batch-1' }],
  });
  await settle();
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);

  expect(rows[0]).not.toContain('En un lot desat');
  expect(rows[1]).toContain('En un lot desat');
  expect(rows[1]).not.toContain('M-2');
  expect(rows[1]).not.toContain('Es pot tornar a cobrar');
  expect(root.textContent).toContain('Bloquejats 1');
});

it('labels a partly paid receipt and shows the issued amount next to the remaining one', async () => {
  const { root, pending, settle, fill, submit } = await setup();
  await fill();
  await submit();
  pending[0].resolve(
    preview([row(1), { ...row(2), amount: '50.00', issuedAmount: '110.00' }]),
  );
  await settle();
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows[0]).not.toContain('Parcialment cobrat');
  expect(rows[1]).toContain('Parcialment cobrat');
  expect(rows[1]).toMatch(/50,00\s€/);
  expect(rows[1]).toMatch(/Import del rebut\s+110,00\s€/);
});
