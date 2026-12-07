import { TestBed } from '@angular/core/testing';
import { CoefficientReview } from './coefficient-review';
import { SessionService } from './session.service';
const review = {
  model: 'Percentage',
  policyVersion: 1,
  propertyCount: 3,
  pendingCount: 1,
  total: '100',
  status: 'MissingValues',
  properties: {
    items: [
      { id: 'a', name: 'Home A', kind: 'Residential', value: '0' },
      { id: 'b', name: 'Home B', kind: 'Commercial', value: null },
    ],
    page: 1,
    pageSize: 50,
    hasNext: false,
  },
};
async function setup() {
  const get = vi.fn().mockResolvedValue(review);
  const post = vi.fn();
  TestBed.configureTestingModule({
    imports: [CoefficientReview],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(CoefficientReview);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  return { fixture, root: fixture.nativeElement as HTMLElement, get, post };
}
it('renders exact totals and distinguishes zero from a pending value in a semantic table', async () => {
  const { root, post } = await setup();
  expect(root.textContent).toContain('100');
  expect(root.textContent).toContain('Revisió pendent');
  expect(root.querySelectorAll('tbody tr')).toHaveLength(2);
  expect(root.querySelector('tbody tr')!.textContent).toMatch(/0\s+%/);
  expect(root.querySelectorAll('tbody tr')[1].textContent).toContain('Pendent');
  expect(root.querySelector('table')!.closest('[role=region]')).not.toBeNull();
  expect(post).not.toHaveBeenCalled();
});
it('filters pending rows without narrowing the global summary', async () => {
  const { fixture, root, get } = await setup();
  get.mockResolvedValue({
    ...review,
    properties: { ...review.properties, items: [review.properties.items[1]] },
  });
  const filter = root.querySelector<HTMLSelectElement>('select')!;
  filter.value = 'pending';
  filter.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('pendingOnly=true'));
  expect(root.textContent).toContain('de 3');
  expect(root.textContent).toContain('100');
  expect(root.querySelectorAll('tbody tr')).toHaveLength(1);
});
it('discards late results after switching community and resets the query context', async () => {
  const { fixture, root, get } = await setup();
  let resolve!: (value: unknown) => void;
  get.mockReturnValueOnce(new Promise((r) => (resolve = r)));
  [...root.querySelectorAll<HTMLButtonElement>('button')]
    .find((b) => b.textContent?.trim() === 'Actualitza la revisió')!
    .click();
  fixture.detectChanges();
  get.mockResolvedValue({ ...review, total: '25', status: 'PercentageTotalInvalid' });
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  resolve({ ...review, total: '999' });
  await fixture.whenStable();
  expect(root.textContent).not.toContain('999');
  expect(root.textContent).toContain('25');
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('/community-b/coefficient-review'));
});
it('keeps an error visible and reloads the review on request', async () => {
  const { fixture, root, get } = await setup();
  get.mockRejectedValueOnce(new Error('Unavailable'));
  [...root.querySelectorAll<HTMLButtonElement>('button')]
    .find((b) => b.textContent?.trim() === 'Actualitza la revisió')!
    .click();
  await fixture.whenStable();
  expect(root.textContent).toContain('No s’ha pogut carregar');
  get.mockResolvedValue(review);
  [...root.querySelectorAll<HTMLButtonElement>('button')]
    .find((b) => b.textContent?.trim() === 'Actualitza la revisió')!
    .click();
  await fixture.whenStable();
  expect(root.querySelector('table')).not.toBeNull();
});
