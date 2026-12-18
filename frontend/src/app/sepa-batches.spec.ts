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
    debtorName: `Persona ${index}`,
    holderVersion: 1,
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

it('explains a line issued for another account than the batch profile', async () => {
  const { root } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(batch({ items: [line(1), line(2, { changed: true, issue: 'account' })] })),
  });

  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows[1]).toContain('Emès per a un altre compte');
  expect(rows[1]).not.toContain('Ha canviat');
  expect(root.textContent).toContain('Hi ha rebuts que han canviat');
});

it('explains a legacy line above the SEPA maximum per order', async () => {
  const { root } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(batch({ items: [line(1), line(2, { changed: true, issue: 'amount' })] })),
  });

  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows[1]).toContain('Supera l’import màxim SEPA');
  expect(rows[1]).not.toContain('Ha canviat');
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
  const items = concepts.map((concept, i) => line(i + 1, { concept, holderVersion: i + 2 }));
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
    holderVersions: [2, 3],
  });
  expect(root.textContent).toContain('abcd');
  expect(button('Descarrega')).toBeDefined();
});

it('reloads and asks for a new review when the holder changed since the review', async () => {
  const items = [line(1, { concept: 'Derrama pati 1-1' })];
  const { root, get, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch({ items })),
  });
  post.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
  root.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
  await settle();
  button('Genera').click();
  await settle();

  expect(get).toHaveBeenCalledTimes(2);
  expect(root.textContent).toContain('El lot ha canviat des de la revisió');
  expect(root.textContent).not.toContain('abcd');
});

it('withholds generation for a line without a reviewed holder version', async () => {
  const items = [line(1, { concept: 'Derrama pati 1-1', holderVersion: null, issue: 'holder' })];
  const { button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch({ items })),
  });
  expect(button('Genera')).toBeUndefined();
});

it('explains per line which names or concepts cannot be written and withholds generation', async () => {
  const items = [
    line(1, {
      concept: 'Derrama pati 1-1',
      payerName: 'Marcel·lí & Fills',
      debtorName: 'Marcel.li i Fills',
      debtorReconstructed: true,
    }),
    line(2, { concept: 'Derrama pati 2-1', payerName: 'Fruites € Verdures', debtorName: null }),
    line(3, { concept: null }),
  ];
  const { root, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch({ items })),
  });
  const rows = [...root.querySelectorAll('tbody tr')].map((tr) => tr.textContent!);
  expect(rows[0]).not.toContain('Titular al fitxer');
  expect(rows[0]).toContain('Marcel.li i Fills');
  expect(rows[0]).toContain('Titular reconstruït de l’historial');
  expect(rows[1]).toContain('Titular del mandat sense verificar o no admès per SEPA');
  expect(rows[2]).toContain('Concepte no admès per SEPA');
  expect(button('Genera')).toBeUndefined();
});

it('records a bank confirmation only after review and removes local cancellation and download', async () => {
  const downloaded = batch({
    state: 'Downloaded',
    version: 3,
    sha256: 'abcd',
    items: [line(1, { concept: 'Quota gener' })],
  });
  const { root, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(downloaded),
  });
  const entry = {
    state: 'Submitted' as const,
    bankDate: '2027-03-02',
    reference: 'ABC',
    evidence: 'Arxiu 23',
  };
  post.mockResolvedValueOnce({
    ...downloaded,
    state: 'Submitted',
    version: 4,
    bankEvents: [{ ...entry, version: 4, recordedAt: '2027-03-02T10:00:00Z' }],
  });
  for (const [id, value] of Object.entries({
    step: entry.state,
    date: entry.bankDate,
    reference: entry.reference,
    evidence: entry.evidence,
  })) {
    const input = root.querySelector<HTMLInputElement>('#bank-' + id)!;
    input.value = value;
    input.dispatchEvent(new Event(id === 'step' ? 'change' : 'input'));
  }
  await settle();
  button('Desa el registre').click();
  expect(post).not.toHaveBeenCalled();
  root.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
  await settle();
  button('Desa el registre').click();
  await settle();
  expect(post).toHaveBeenCalledExactlyOnceWith(`${base}/batch-1/bank-events`, {
    version: 3,
    ...entry,
  });
  expect(root.textContent).toContain('Arxiu 23');
  expect(button('Cancel·la')).toBeUndefined();
  expect(button('Descarrega')).toBeUndefined();
  expect(root.querySelector('#bank-step')).toBeNull();
});

it('only offers confirmation after a pending approval even when the profile has changed', async () => {
  const { root, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(batch({ state: 'PendingApproval', profileChanged: true })),
  });
  expect(
    [...root.querySelectorAll<HTMLOptionElement>('#bank-step option')].map((o) => o.value),
  ).toEqual(['', 'Submitted']);
  expect(button('Cancel·la')).toBeUndefined();
  expect(root.textContent).toContain('revisa la incidència');
});

it('requires a new confirmation when switching order decisions and submits only the reviewed line', async () => {
  const order = { endToEndId: 'abc', remaining: '10.00', history: [], payments: [] };
  const source = batch({ state: 'Submitted', items: [line(1, { order })] });
  const { root, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(source),
  });
  post.mockResolvedValueOnce({
    ...source,
    items: [
      line(1, {
        released: true,
        order: {
          ...order,
          history: [
            {
              version: 1,
              kind: 'Cancelled',
              allocation: null,
              reason: 'Definitiu',
              evidence: 'DOC',
              recordedAt: '2027-03-01T10:00:00Z',
            },
          ],
        },
      }),
    ],
  });
  button('Revisa l’ordre').click();
  await settle();
  const modal = openFormModal()!;
  const select = modal.querySelector<HTMLSelectElement>('#order-action')!;
  expect([...select.options].map((o) => o.value)).toEqual(['', 'Rejected', 'Cancelled']);
  for (const [id, value] of [
    ['order-evidence', 'DOC'],
    ['order-reason', 'Definitiu'],
  ]) {
    const input = modal.querySelector<HTMLInputElement>('#' + id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }
  for (const action of ['Rejected', 'Cancelled']) {
    select.value = action;
    select.dispatchEvent(new Event('change'));
    await settle();
    expect(modalButton('Desa el resultat').disabled).toBe(true);
    modal.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
    await settle();
    expect(modalButton('Desa el resultat').disabled).toBe(false);
  }
  modalButton('Desa el resultat').click();
  await settle();
  expect(post).toHaveBeenCalledExactlyOnceWith(`${base}/batch-1/orders/abc/events`, {
    kind: 'Cancelled',
    version: 0,
    batchVersion: source.version,
    allocation: null,
    bankReturn: null,
    confirmed: true,
    evidence: 'DOC',
    reason: 'Definitiu',
  });
  expect(root.textContent).toContain('Reserva alliberada');
});

it('offers a reviewed release only for a return on the linked payment', async () => {
  const order = {
    endToEndId: 'abc',
    remaining: '10.00',
    history: [
      {
        kind: 'Matched' as const,
        version: 1,
        allocation: 'p',
        reason: 'Nota',
        evidence: 'Doc',
        recordedAt: '2027-03-01T10:00:00Z',
      },
    ],
    payments: [
      {
        allocation: 'p',
        sourceRow: 'row',
        paidOn: '2027-03-01',
        creditAmount: '10.00',
        allocatedAmount: '10.00',
        bankReference: 'REF',
        rowNumber: 1,
        bankReturn: 'return-id',
        returnReason: 'Retorn',
      },
    ],
  };
  const { root, button, settle } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(batch({ state: 'Submitted', items: [line(1, { order })] })),
  });
  expect(root.textContent).toContain('Devolució pendent de revisió');
  button('Revisa l’ordre').click();
  await settle();
  expect(
    [...openFormModal()!.querySelectorAll<HTMLOptionElement>('#order-action option')].map(
      (o) => o.value,
    ),
  ).toEqual(['', 'Returned', 'Corrected']);
  modalButton('Torna').click();
  await settle();
});

it('tells equal credits apart by bank reference and allocated amount and shows who recorded each result', async () => {
  const credit = (allocation: string, reference: string, row: number, amount = '10.00') => ({
    allocation,
    sourceRow: 'row-' + allocation,
    paidOn: '2027-03-05',
    creditAmount: amount,
    allocatedAmount: '10.00',
    bankReference: reference,
    rowNumber: row,
    bankReturn: null,
    returnReason: null,
  });
  const order = {
    endToEndId: 'abc',
    remaining: '10.00',
    history: [
      {
        kind: 'Corrected' as const,
        version: 1,
        allocation: null,
        reason: 'Revisió',
        evidence: 'Doc',
        recordedAt: '2027-03-01T10:00:00Z',
        actorName: 'Gestora Fictícia',
      },
      {
        kind: 'Corrected' as const,
        version: 2,
        allocation: null,
        reason: 'Revisió',
        evidence: 'Doc',
        recordedAt: '2027-03-02T10:00:00Z',
        actorName: null,
      },
    ],
    payments: [
      credit('a', 'RCB 0001', 3),
      credit('b', 'RCB 0002', 4),
      credit('c', 'REMESA FEBRER', 5, '250.00'),
    ],
  };
  const { button, settle } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(batch({ state: 'Submitted', items: [line(1, { order })] })),
  });
  button('Revisa l’ordre').click();
  await settle();
  const modal = openFormModal()!;
  const options = [...modal.querySelectorAll<HTMLOptionElement>('#order-action option')]
    .filter((o) => ['a', 'b', 'c'].includes(o.value))
    .map((o) => o.textContent!.replace(/\s+/g, ' '));
  expect(options).toHaveLength(3);
  expect(new Set(options).size).toBe(3);
  expect(options[0]).toContain('RCB 0001');
  expect(options[0]).toContain('fila 3');
  expect(options[1]).toContain('RCB 0002');
  expect(options[2]).toMatch(/imputat 10,00\s€ de 250,00\s€/);
  expect(options.join()).not.toContain('row-');
  expect(modal.textContent).toContain('Registrat per Gestora Fictícia');
  expect(modal.textContent).toContain('Registrat per Administrador');
  modalButton('Torna').click();
  await settle();
});

it('summarises all pages in exact cents and filters mixed outcomes without treating a zero balance as paid', async () => {
  const baseOrder = { endToEndId: 'id', remaining: '0.00', payments: [], history: [] };
  const match = {
    version: 1,
    kind: 'Matched' as const,
    allocation: 'p',
    reason: 'Nota',
    evidence: 'Doc',
    recordedAt: '2027-03-01T10:00:00Z',
  };
  const payment = {
    allocation: 'p',
    sourceRow: 'row',
    paidOn: '2027-03-01',
    creditAmount: '500.00',
    allocatedAmount: '500.00',
    bankReference: 'REF',
    rowNumber: 1,
    bankReturn: null,
    returnReason: null,
  };
  const items = Array.from({ length: 25 }, (_, i) => line(i + 1, { order: baseOrder }));
  items.push(
    line(26, {
      amount: '9007199254740993.01',
      order: { ...baseOrder, history: [match], payments: [payment] },
    }),
    line(27, { order: { ...baseOrder, history: [match] } }),
    line(28, {
      order: { ...baseOrder, history: [match], payments: [{ ...payment, bankReturn: 'r' }] },
    }),
    line(29, { order: { ...baseOrder, history: [{ ...match, kind: 'Returned' }] } }),
    line(30, { order: { ...baseOrder, history: [{ ...match, kind: 'Rejected' }] } }),
    line(31, { order: { ...baseOrder, history: [{ ...match, kind: 'Cancelled' }] } }),
    line(32, { order: { ...baseOrder, history: [{ ...match, kind: 'Corrected' }] } }),
  );
  const { root, settle } = await setup('batch-1', {
    [`${base}/batch-1`]: () =>
      Promise.resolve(
        batch({ state: 'Submitted', items, itemCount: 32, total: '9007199254741303.01' }),
      ),
  });
  const filter = (key: string) => root.querySelector<HTMLButtonElement>(`[data-result="${key}"]`)!;
  const rows = () => root.querySelectorAll('tbody tr');
  expect(rows()).toHaveLength(25);
  expect(filter('All').textContent!.replaceAll('.', '')).toContain('9007199254741303,01');
  expect(filter('Pending').textContent).toContain('260,00');
  expect(filter('Incidents').textContent).toContain('50,00');
  for (const [key, count] of [
    ['Incidents', 5],
    ['Reversed', 1],
    ['Review', 1],
    ['Returned', 1],
    ['Paid', 1],
    ['Pending', 25],
  ] as const) {
    filter(key).click();
    await settle();
    expect(filter(key).getAttribute('aria-pressed')).toBe('true');
    expect(rows()).toHaveLength(count);
    expect(filter('All').textContent).toContain('32');
  }
});

it('shows an empty result without losing the batch totals', async () => {
  const { root, settle } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(batch({ state: 'Uploaded' })),
  });
  root.querySelector<HTMLButtonElement>('[data-result="Paid"]')!.click();
  await settle();
  expect(root.textContent).toContain('Cap ordre amb aquest filtre');
  expect(root.querySelector('[data-result="All"]')!.textContent).toContain('20,00');
});

it('closes the entire reviewed revision only after manual confirmation, even under a filter', async () => {
  const revision = 'a'.repeat(64);
  const closed = { revision, actor: 'admin', recordedAt: '2027-03-10T10:00:00Z' };
  const source = batch({
    state: 'Submitted',
    closure: { status: 'Ready', revision, canClose: true, history: [] },
  });
  const { root, post, settle, button } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(source),
  });
  post.mockResolvedValueOnce({
    ...source,
    closure: { status: 'Closed', revision, canClose: false, history: [closed] },
  });
  root.querySelector<HTMLButtonElement>('[data-result="Paid"]')!.click();
  await settle();
  expect(button('Tanca la remesa').disabled).toBe(true);
  root.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
  await settle();
  button('Tanca la remesa').click();
  await settle();
  expect(post).toHaveBeenCalledExactlyOnceWith(`${base}/batch-1/closures`, {
    revision,
    confirmed: true,
  });
  expect(root.textContent).toContain('Remesa tancada');
  expect(root.textContent).toContain('Tancament 1');
  expect(button('Tanca la remesa')).toBeUndefined();
});

it('reloads a stale closure and preserves its history while review is pending', async () => {
  const history = [{ revision: 'a', actor: 'admin', recordedAt: '2027-03-10T10:00:00Z' }];
  const review = (canClose: boolean) =>
    batch({ state: 'Submitted', closure: { status: 'Review', canClose, revision: 'b', history } });
  const { root, post, get, button, settle } = await setup('batch-1', {
    [`${base}/batch-1`]: () => Promise.resolve(review(true)),
  });
  get.mockResolvedValueOnce(review(false));
  post.mockRejectedValueOnce(new HttpErrorResponse({ status: 409 }));
  root.querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
  await settle();
  button('Tanca la remesa').click();
  await settle();
  expect(root.textContent).toContain('Cal tornar a revisar');
  expect(root.textContent).toContain('Tancament 1');
  expect(root.textContent).toContain('La remesa ha canviat');
  expect(button('Tanca la remesa')).toBeUndefined();
});
