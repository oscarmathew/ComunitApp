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
      path.includes('/people?') ? [{ id: 'person-a', name: 'Anna' }] : rows,
    );
  const post = vi.fn().mockResolvedValue(null);
  TestBed.configureTestingModule({
    providers: [
      { provide: LOCALE_ID, useValue: 'ca' },
      { provide: SessionService, useValue: { get, post } },
    ],
  });
  const fixture = TestBed.createComponent(Ownerships);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('propertyId', 'property-a');
  fixture.componentRef.setInput('propertyName', 'Flat A');
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const click = async (label: string) => {
    [...root.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === label)!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const input = root.querySelector<HTMLInputElement | HTMLSelectElement>(id)!;
    input.value = value;
    input.dispatchEvent(new Event(input.tagName === 'SELECT' ? 'change' : 'input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}

it('only creates a link after explicit selection of a person and start date', async () => {
  const { root, click, fill, post } = await setup();
  expect(root.querySelector('#ownership-person')).toBeNull();
  await click('Afegeix un titular');
  await fill('#ownership-person', 'person-a');
  await fill('#ownership-from', '2026-01-01');
  await click('Desa la titularitat');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships',
    { personId: 'person-a', validFrom: '2026-01-01', validTo: null },
  );
  expect(root.querySelector('#ownership-person')).toBeNull();
});

it('preserves the version when finalizing and never shows a creation form during finalization', async () => {
  const { root, click, fill, post } = await setup([record]);
  await click('Finalitza');
  expect(root.querySelector('#ownership-person')).toBeNull();
  await fill('#ownership-to', '2026-02-01');
  await click('Desa la finalització');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships/ownership-a/end',
    { validTo: '2026-02-01', version: 3 },
    'PUT',
  );
  expect(root.querySelector('#ownership-to')).toBeNull();
});

it('cancels without sending a mutation and retains historical closed periods', async () => {
  const { root, click, post } = await setup([{ ...record, validTo: '2026-02-01' }]);
  expect(root.querySelector('tbody')?.textContent).toContain('01/02/2026');
  expect(
    [...root.querySelectorAll('button')].some(
      (button) => button.textContent?.trim() === 'Finalitza',
    ),
  ).toBe(false);
  await click('Afegeix un titular');
  await click('Cancel·la');
  expect(post).not.toHaveBeenCalled();
  expect(root.querySelector('#ownership-person')).toBeNull();
});

it('keeps ownership pagination stable when the page changes', async () => {
  const { click, get } = await setup(
    Array.from({ length: 50 }, (_, index) => ({ ...record, id: `ownership-${index}` })),
  );
  await click('Següent');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/properties/property-a/ownerships?page=2&pageSize=50',
  );
});

it('does not allow a person from a previous community to remain selected', async () => {
  const { fixture, root, click, fill, post } = await setup();
  await click('Afegeix un titular');
  await fill('#ownership-person', 'person-a');
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect(root.querySelector('#ownership-person')).toBeNull();
  expect(post).not.toHaveBeenCalled();
});

it('registers a closed historical period without a separate finalization request', async () => {
  const { click, fill, post, root } = await setup([record]);
  await click('Afegeix un titular');
  await fill('#ownership-person', 'person-a');
  await fill('#ownership-from', '2020-01-01');
  await fill('#ownership-until', '2025-12-31');
  await click('Desa la titularitat');
  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/properties/property-a/ownerships',
    { personId: 'person-a', validFrom: '2020-01-01', validTo: '2025-12-31' },
  );
  expect(root.querySelector('#ownership-until')).toBeNull();
});

it('blocks historical registration with a final date before the initial date', async () => {
  const { click, fill, post, root } = await setup();
  await click('Afegeix un titular');
  await fill('#ownership-person', 'person-a');
  await fill('#ownership-from', '2020-02-01');
  await fill('#ownership-until', '2020-01-31');
  const save = [...root.querySelectorAll<HTMLButtonElement>('button')].find(
    (button) => button.textContent?.trim() === 'Desa la titularitat',
  )!;
  expect(save.disabled).toBe(true);
  expect(post).not.toHaveBeenCalled();
});
