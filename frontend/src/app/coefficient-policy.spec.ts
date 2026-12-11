import { openFormModal } from './shared/form-modal/form-modal.testing';
import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CoefficientPolicy } from './coefficient-policy';
import { SessionService } from './session.service';

async function setup(version = 0) {
  const state = {
    model: 'Percentage',
    version,
    effectiveFrom: version ? '2026-12-06T10:00:00Z' : null,
    reason: version ? 'Initial' : null,
  };
  const get = vi.fn().mockResolvedValue(state);
  const post = vi.fn().mockResolvedValue(null);
  TestBed.configureTestingModule({
    providers: [
      { provide: LOCALE_ID, useValue: 'ca' },
      { provide: SessionService, useValue: { get, post } },
    ],
  });
  const fixture = TestBed.createComponent(CoefficientPolicy);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === label)!
      .click();
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click };
}

it('starts with the percentage default and opens no form until requested', async () => {
  const { root, click, post } = await setup();
  expect(root.textContent).toContain('Per defecte');
  expect((openFormModal() ?? root).querySelector('#coefficient-model')).toBeNull();
  await click('Configura el model');
  await click('Cancel·la');
  expect((openFormModal() ?? root).querySelector('#coefficient-model')).toBeNull();
  expect(post).not.toHaveBeenCalled();
});

it('requires a reason and submits the loaded version when the community model changes', async () => {
  const { root, fixture, click, post, get } = await setup(1);
  await click('Configura el model');
  const select = (openFormModal() ?? root).querySelector<HTMLSelectElement>('#coefficient-model')!;
  select.value = 'RelativeWeight';
  select.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  const save = () =>
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent?.trim() === 'Desa el model',
    )!;
  expect(save().disabled).toBe(true);
  const reason = (openFormModal() ?? root).querySelector<HTMLTextAreaElement>(
    '#coefficient-reason',
  )!;
  reason.value = 'Community decision';
  reason.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  get.mockResolvedValueOnce({
    model: 'RelativeWeight',
    version: 2,
    effectiveFrom: '2026-12-06T11:00:00Z',
    reason: 'Community decision',
  });
  await click('Desa el model');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/coefficient-policy',
    { model: 'RelativeWeight', reason: 'Community decision', version: 1 },
    'PUT',
  );
  expect((openFormModal() ?? root).querySelector('#coefficient-model')).toBeNull();
  expect(root.textContent).toContain('Pesos relatius');
});

it('clears an unfinished editor when the community changes', async () => {
  const { fixture, click, root, post, get } = await setup();
  await click('Configura el model');
  get.mockResolvedValueOnce({
    model: 'RelativeWeight',
    version: 1,
    effectiveFrom: '2026-12-06T11:00:00Z',
    reason: 'Other community',
  });
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect((openFormModal() ?? root).querySelector('#coefficient-model')).toBeNull();
  expect(root.textContent).toContain('Pesos relatius');
  expect(post).not.toHaveBeenCalled();
});
