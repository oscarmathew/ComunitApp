import { openFormModal } from './shared/form-modal/form-modal.testing';
import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Ownerships } from './ownerships';
import { SessionService } from './session.service';

const record = {
  id: 'ownership-a',
  propertyId: 'property-a',
  personId: 'person-a',
  personName: 'Anna',
  validFrom: '2026-01-01',
  validTo: null,
  version: 3,
};
async function setup(rows: object[] = []) {
  const get = vi
    .fn()
    .mockImplementation(async (path: string) =>
      path.includes('/people?')
        ? { items: [{ id: 'person-a', name: 'Anna' }], hasNext: false }
        : rows,
    );
  const post = vi.fn().mockResolvedValue(null);
  TestBed.configureTestingModule({
    imports: [Ownerships],
    providers: [
      { provide: LOCALE_ID, useValue: 'ca' },
      { provide: SessionService, useValue: { get, post } },
    ],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(Ownerships);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('propertyId', 'property-a');
  fixture.componentRef.setInput('propertyName', 'Flat A');
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find(
        (button) => (button.getAttribute('aria-label') ?? button.textContent?.trim()) === label,
      )!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const input = (openFormModal() ?? root).querySelector<HTMLInputElement | HTMLSelectElement>(
      id,
    )!;
    input.value = value;
    input.dispatchEvent(new Event(input.tagName === 'SELECT' ? 'change' : 'input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}

it('only creates a link after explicit selection of a person and start date', async () => {
  const { root, click, fill, post } = await setup();
  expect((openFormModal() ?? root).querySelector('#ownership-person')).toBeNull();
  await click('Afegeix un titular');
  await click('Anna');
  await fill('#ownership-from', '2026-01-01');
  await click('Desa la titularitat');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships',
    { personId: 'person-a', validFrom: '2026-01-01', validTo: null },
  );
  expect((openFormModal() ?? root).querySelector('#ownership-person')).toBeNull();
});

it('preserves the version when finalizing and never shows a creation form during finalization', async () => {
  const { root, click, fill, post } = await setup([record]);
  await click('Finalitza la titularitat');
  expect((openFormModal() ?? root).querySelector('#ownership-person')).toBeNull();
  await fill('#ownership-to', '2026-02-01');
  await click('Desa la finalització');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships/ownership-a/end',
    { validTo: '2026-02-01', version: 3 },
    'PUT',
  );
  expect((openFormModal() ?? root).querySelector('#ownership-to')).toBeNull();
});

it('cancels without sending a mutation and retains historical closed periods', async () => {
  const { root, click, post } = await setup([{ ...record, validTo: '2026-02-01' }]);
  expect((openFormModal() ?? root).querySelector('tbody')?.textContent).toContain('01/02/2026');
  expect(
    [...(openFormModal() ?? root).querySelectorAll('button')].some(
      (button) => button.getAttribute('aria-label') === 'Finalitza la titularitat',
    ),
  ).toBe(false);
  await click('Afegeix un titular');
  await click('Cancel·la');
  expect(post).not.toHaveBeenCalled();
  expect((openFormModal() ?? root).querySelector('#ownership-person')).toBeNull();
});

it('keeps ownership pagination stable when the page changes', async () => {
  const { click, get } = await setup(
    Array.from({ length: 50 }, (_, index) => ({ ...record, id: `ownership-${index}` })),
  );
  await click('Següent');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships?page=2&pageSize=50&window=true&sortBy=validFrom&descending=true',
  );
});

it('does not allow a person from a previous community to remain selected', async () => {
  const { fixture, root, click, fill, post } = await setup();
  await click('Afegeix un titular');
  await click('Anna');
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect((openFormModal() ?? root).querySelector('#ownership-person')).toBeNull();
  expect(post).not.toHaveBeenCalled();
});

it('registers a closed historical period without a separate finalization request', async () => {
  const { click, fill, post, root } = await setup([record]);
  await click('Afegeix un titular');
  await click('Anna');
  await fill('#ownership-from', '2020-01-01');
  await fill('#ownership-until', '2025-12-31');
  await click('Desa la titularitat');
  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/properties/property-a/ownerships',
    { personId: 'person-a', validFrom: '2020-01-01', validTo: '2025-12-31' },
  );
  expect((openFormModal() ?? root).querySelector('#ownership-until')).toBeNull();
});

it('blocks historical registration with a final date before the initial date', async () => {
  const { click, fill, post, root } = await setup();
  await click('Afegeix un titular');
  await click('Anna');
  await fill('#ownership-from', '2020-02-01');
  await fill('#ownership-until', '2020-01-31');
  const save = [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
    (button) => button.textContent?.trim() === 'Desa la titularitat',
  )!;
  expect(save.disabled).toBe(true);
  expect(post).not.toHaveBeenCalled();
});

it('requires a changed value and a reason before submitting a correction with the original version', async () => {
  const { click, fill, root, post, fixture } = await setup([record]);
  await click('Rectifica la titularitat');
  expect((openFormModal() ?? root).querySelector('#ownership-to')).toBeNull();
  expect((openFormModal() ?? root).querySelector<HTMLInputElement>('#ownership-from')?.value).toBe(
    '2026-01-01',
  );
  await fill('#ownership-from', '2026-01-02');
  const save = () =>
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent?.trim() === 'Desa la rectificació',
    )!;
  expect(save().disabled).toBe(true);
  const reason = (openFormModal() ?? root).querySelector<HTMLTextAreaElement>(
    '#ownership-correction-reason',
  )!;
  reason.value = 'Correct start date';
  reason.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  await click('Desa la rectificació');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships/ownership-a/corrections',
    {
      personId: 'person-a',
      validFrom: '2026-01-02',
      validTo: null,
      reason: 'Correct start date',
      version: 3,
    },
  );
  expect((openFormModal() ?? root).querySelector('#ownership-correction-reason')).toBeNull();
});

it('offers no mutations for superseded records and can cancel a correction without writing', async () => {
  const { click, post, root } = await setup([{ ...record, isSuperseded: true }]);
  expect((openFormModal() ?? root).querySelector('tbody')?.textContent).toContain('Rectificada');
  expect(
    [...(openFormModal() ?? root).querySelectorAll('button')].some((button) =>
      ['Rectifica la titularitat', 'Finalitza la titularitat'].includes(
        button.getAttribute('aria-label') ?? '',
      ),
    ),
  ).toBe(false);
  await click('Afegeix un titular');
  await click('Cancel·la');
  expect(post).not.toHaveBeenCalled();
});

it('shows correction audit snapshots in a read-only history view', async () => {
  const { get, click, root, post, fixture } = await setup([record]);
  fixture.componentRef.setInput('timeZone', 'W. Europe Standard Time');
  get.mockResolvedValueOnce([
    {
      id: 'correction-a',
      originalOwnershipId: 'original',
      replacementOwnershipId: 'replacement',
      originalPersonName: 'Anna',
      originalValidFrom: '2025-01-01',
      originalValidTo: null,
      replacementPersonName: 'Bernat',
      replacementValidFrom: '2025-01-02',
      replacementValidTo: null,
      reason: 'Wrong owner recorded',
      correctedByName: 'admin@example.test',
      correctedAt: '2026-12-06T12:00:00Z',
    },
  ]);
  await click('Historial de rectificacions');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships/corrections?page=1&pageSize=50',
  );
  expect(root.textContent).toContain('Wrong owner recorded');
  expect(root.textContent).toContain('Anna');
  expect(root.textContent).toContain('Bernat');
  expect(root.textContent).toContain('admin@example.test');
  expect(root.textContent).toContain('UTC');
  expect((openFormModal() ?? root).querySelector('#ownership-correction-reason')).toBeNull();
  expect(post).not.toHaveBeenCalled();
});

it('loads one bounded page of people and loads the next only on request', async () => {
  const { click, get, root } = await setup();
  get.mockImplementation(async (path: string) =>
    path.includes('/people?')
      ? {
          items: path.includes('page=2')
            ? [{ id: 'person-next', name: 'Next person' }]
            : [{ id: 'person-a', name: 'Anna' }],
          hasNext: !path.includes('page=2'),
        }
      : [],
  );
  await click('Afegeix un titular');
  expect(get.mock.calls.filter(([url]) => url.includes('/people?'))).toHaveLength(1);
  await click('Més persones');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/people?window=true&page=2&pageSize=50&sortBy=name&search=',
  );
  expect((openFormModal() ?? root).querySelector('[role=listbox]')?.textContent).toContain(
    'Next person',
  );
});

it('searches live on the server and clears a previous selection after typing', async () => {
  const { fixture, click, fill, get, root } = await setup();
  await click('Afegeix un titular');
  await click('Anna');
  await fill('#ownership-person-search', 'jose');
  await new Promise((resolve) => setTimeout(resolve, 250));
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/people?window=true&page=1&pageSize=50&sortBy=name&search=jose',
  );
  const save = [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
    (x) => x.textContent?.trim() === 'Desa la titularitat',
  )!;
  expect(save.disabled).toBe(true);
});
