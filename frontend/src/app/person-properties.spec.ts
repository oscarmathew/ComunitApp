import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PersonProperties } from './person-properties';
import { SessionService } from './session.service';

const flat = {
  id: 'ownership-flat',
  propertyId: 'flat',
  propertyName: '1r 1a',
  propertyKind: 'Residential',
  validFrom: '2025-01-01',
  validTo: null,
  isSuperseded: false,
};
const shop = {
  ...flat,
  id: 'ownership-shop',
  propertyId: 'shop',
  propertyName: 'Local 1',
  propertyKind: 'Commercial',
  validTo: '2025-12-31',
  isSuperseded: true,
};
async function setup(rows: object[] = [flat, shop]) {
  const get = vi.fn().mockResolvedValue(rows);
  TestBed.configureTestingModule({
    providers: [
      { provide: LOCALE_ID, useValue: 'ca' },
      { provide: SessionService, useValue: { get } },
    ],
  });
  const fixture = TestBed.createComponent(PersonProperties);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('personId', 'person-a');
  fixture.componentRef.setInput('personName', 'Anna');
  await fixture.whenStable();
  return { fixture, root: fixture.nativeElement as HTMLElement, get };
}

it('shows several property types and explicitly labels superseded historical periods', async () => {
  const { root } = await setup();
  expect(root.querySelector('tbody')?.textContent).toContain('1r 1a');
  expect(root.querySelector('tbody')?.textContent).toContain('Local 1');
  expect(root.querySelector('tbody')?.textContent).toContain('Rectificada');
  expect(root.querySelector('tbody')?.textContent).toContain('31/12/2025');
  expect(root.querySelector('input:not([type="search"])')).toBeNull();
});

it('submits the property search as a read request and resets its page', async () => {
  const { fixture, root, get } = await setup();
  const input = root.querySelector<HTMLInputElement>('#person-property-search')!;
  input.value = 'Local';
  input.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  get.mockResolvedValueOnce([shop]);
  input.closest('form')!.querySelector<HTMLButtonElement>('button')!.click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/people/person-a/ownerships?page=1&pageSize=50&window=true&sortBy=name&descending=false&search=Local',
  );
  expect(root.querySelector('tbody')?.textContent).not.toContain('1r 1a');
});

it('keeps pagination stable and discards a late response from the previous community', async () => {
  const { fixture, root, get } = await setup(
    Array.from({ length: 50 }, (_, index) => ({ ...flat, id: `row-${index}` })),
  );
  let finish!: (rows: object[]) => void;
  get.mockReturnValueOnce(new Promise<object[]>((resolve) => (finish = resolve)));
  [...root.querySelectorAll<HTMLButtonElement>('button')]
    .find((button) => button.textContent?.trim() === 'Següent')!
    .click();
  fixture.detectChanges();
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/people/person-a/ownerships?page=2&pageSize=50&window=true&sortBy=name&descending=false&search=',
  );
  get.mockResolvedValueOnce([shop]);
  fixture.componentRef.setInput('communityId', 'community-b');
  fixture.detectChanges();
  await fixture.whenStable();
  finish([flat]);
  await fixture.whenStable();
  expect(root.querySelector('tbody')?.textContent).toContain('Local 1');
  expect(root.querySelector('tbody')?.textContent).not.toContain('1r 1a');
});
