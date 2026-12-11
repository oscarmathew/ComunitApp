import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { PropertyCoefficient } from './property-coefficient';
import { SessionService } from './session.service';
async function setup(value: string | null = null, policyVersion = 1) {
  const state = {
    model: 'Percentage',
    policyVersion,
    version: value === null ? 0 : 1,
    value,
    effectiveFrom: value === null ? null : '2026-12-06T10:00:00Z',
  };
  const get = vi.fn().mockResolvedValue(state);
  const post = vi.fn().mockResolvedValue(null);
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(PropertyCoefficient);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('propertyId', 'property-a');
  fixture.componentRef.setInput('propertyName', 'Home');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => b.textContent?.trim() === label)!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const field = (openFormModal() ?? root).querySelector<HTMLInputElement>(id)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}
it('distinguishes a pending coefficient from zero and requires an explicit model', async () => {
  const { root, click } = await setup('0');
  expect(root.textContent).not.toContain('Pendent d’informar');
  await click('Configura el coeficient');
  expect(
    (openFormModal() ?? root).querySelector<HTMLInputElement>('#property-coefficient-value')!.value,
  ).toBe('0');
  await click('Cancel·la');
  expect((openFormModal() ?? root).querySelector('form')).toBeNull();
});
it('does not open a value editor before the community model is confirmed', async () => {
  const { root } = await setup(null, 0);
  expect(root.textContent).toContain('Pendent d’informar');
  expect(root.textContent).toContain('Confirma primer');
  expect((openFormModal() ?? root).querySelector('form')).toBeNull();
});
it('keeps decimal input exact, normalizes a comma and submits both versions', async () => {
  const { root, click, fill, post, get } = await setup();
  await click('Configura el coeficient');
  await fill('#property-coefficient-value', '12,1234567');
  await fill('#property-coefficient-reason', 'Setup');
  expect(
    (openFormModal() ?? root).querySelector<HTMLButtonElement>('button[type=submit]')!.disabled,
  ).toBe(true);
  await fill('#property-coefficient-value', '12,123456');
  get.mockResolvedValue({
    model: 'Percentage',
    policyVersion: 1,
    version: 1,
    value: '12.123456',
    effectiveFrom: '2026-12-06T10:00:00Z',
  });
  await click('Desa el coeficient');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/properties/property-a/coefficient',
    { value: '12.123456', reason: 'Setup', version: 0, policyVersion: 1 },
    'PUT',
  );
  expect((openFormModal() ?? root).querySelector('form')).toBeNull();
  expect(root.textContent).toContain('12,123456');
});
it('retains the editor on a conflict and clears it when the property changes', async () => {
  const { fixture, root, click, fill, post, get } = await setup();
  await click('Configura el coeficient');
  await fill('#property-coefficient-value', '12');
  await fill('#property-coefficient-reason', 'Setup');
  post.mockRejectedValue(new Error('Conflict'));
  await click('Desa el coeficient');
  expect(
    (openFormModal() ?? root).querySelector<HTMLInputElement>('#property-coefficient-value')!.value,
  ).toBe('12');
  get.mockResolvedValue({
    model: 'Percentage',
    policyVersion: 1,
    version: 0,
    value: null,
    effectiveFrom: null,
  });
  fixture.componentRef.setInput('propertyId', 'property-b');
  await fixture.whenStable();
  expect((openFormModal() ?? root).querySelector('form')).toBeNull();
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/properties/property-b/coefficient',
  );
});
