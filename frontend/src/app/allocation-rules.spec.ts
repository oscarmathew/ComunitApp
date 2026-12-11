import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { AllocationRules } from './allocation-rules';
import { SessionService } from './session.service';

const rule = {
  id: 'rule-a',
  name: 'Ascensor',
  method: 'Coefficient',
  expenseCategoryId: null,
  participantCount: 2,
  version: 1,
  effectiveFrom: '2026-12-10T12:00:00Z',
};
const properties = {
  items: [
    { id: 'p1', name: '1A', isArchived: false },
    { id: 'p2', name: '1B', isArchived: false },
    { id: 'p3', name: '1C', isArchived: true },
  ],
  hasNext: false,
};
async function setup() {
  const get = vi.fn().mockImplementation((path: string) => {
    if (path.includes('/properties')) return Promise.resolve(properties);
    if (path.includes('/expense-categories')) return Promise.resolve({ items: [], hasNext: false });
    if (path.includes('/preview'))
      return Promise.resolve({
        amount: '100.00',
        method: 'Coefficient',
        at: '2026-12-10T12:00:00Z',
        shares: [
          { propertyId: 'p1', propertyName: '1A', weight: '1', amount: '50.00' },
          { propertyId: 'p2', propertyName: '1B', weight: '1', amount: '50.00' },
        ],
        excluded: [{ propertyId: 'p3', propertyName: '1C', reason: 'archived' }],
      });
    return Promise.resolve([rule]);
  });
  const post = vi.fn().mockResolvedValue(null);
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(AllocationRules);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => b.textContent?.trim() === label || b.getAttribute('aria-label') === label)!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const input = (openFormModal() ?? root).querySelector<HTMLInputElement>(id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}

it('creates a rule with active properties preselected and archived ones hidden', async () => {
  const { root, click, fill, post } = await setup();
  expect((openFormModal() ?? root).textContent).toContain('Ascensor');
  await click('Afegeix una regla');
  expect((openFormModal() ?? root).querySelectorAll('input[type=checkbox]').length).toBe(2);
  await fill('#allocation-name', 'Escala');
  await fill('#allocation-reason', 'Acord junta');
  await click('Desa la regla');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/allocation-rules',
    {
      name: 'Escala',
      method: 'Coefficient',
      expenseCategoryId: null,
      propertyIds: ['p1', 'p2'],
      reason: 'Acord junta',
      version: 0,
    },
    'POST',
  );
});

it('previews a split and lists archived exclusions', async () => {
  const { root, click, fill, get } = await setup();
  await click('Calcula');
  await fill('#allocation-amount', '100');
  await click('Calcula');
  expect(get).toHaveBeenCalledWith(
    '/api/communities/community-a/allocation-rules/rule-a/preview?amount=100',
  );
  expect((openFormModal() ?? root).textContent).toContain('50.00');
  expect((openFormModal() ?? root).textContent).toContain('1C');
});

it('ignores a previous community edit response after switching communities', async () => {
  const { fixture, root, get } = await setup();
  let resolve!: (value: unknown) => void;
  get.mockImplementationOnce(
    () =>
      new Promise((done) => {
        resolve = done;
      }),
  );
  (openFormModal() ?? root).querySelector<HTMLButtonElement>('button[aria-label="Edita"]')!.click();
  fixture.componentRef.setInput('communityId', 'community-b');
  fixture.detectChanges();
  resolve({ ...rule, propertyIds: ['p1'] });
  await fixture.whenStable();
  expect((openFormModal() ?? root).querySelector('#allocation-name')).toBeNull();
  expect(
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent?.trim() === 'Afegeix una regla',
    )!.disabled,
  ).toBe(false);
});

it('retains existing archived participants while editing, with explicit removal', async () => {
  const { root, get, click, fill, post } = await setup();
  get.mockImplementationOnce(() => Promise.resolve({ ...rule, propertyIds: ['p1', 'p3'] }));
  await click('Edita');
  expect((openFormModal() ?? root).textContent).toContain('(Arxivada)');
  await fill('#allocation-reason', 'Canvi de nom');
  await click('Desa la regla');
  expect(post.mock.calls[0][1].propertyIds).toEqual(['p1', 'p3']);
});

it('loads subsequent pages and sorts on the server', async () => {
  const { fixture, root, get, click } = await setup();
  expect(get).toHaveBeenCalledWith(expect.stringContaining('window=true&sortBy=name'));
  get.mockResolvedValueOnce({ items: [rule], hasNext: true });
  await click('Actualitza la taula');
  await click('Següent');
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('?page=2&'));
  (openFormModal() ?? root).querySelector<HTMLButtonElement>('th button')!.click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('sortBy=name&descending=true'));
  await click('Opcions de la taula');
  expect(document.body.textContent).toContain('Densitat');
});
