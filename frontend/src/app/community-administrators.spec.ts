import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { CommunityAdministrators } from './community-administrators';
import { SessionService } from './session.service';
it('changes a role only through the platform endpoint with a reason and the current version', async () => {
  const member = {
    personId: 'person-a',
    personName: 'Persona fictícia',
    email: 'member@example.test',
    enabled: true,
    administrator: false,
    version: 4,
  };
  const get = vi.fn().mockResolvedValue({ items: [member], hasNext: false });
  const post = vi.fn().mockResolvedValue(true);
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(CommunityAdministrators);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((x) => (x.getAttribute('aria-label') ?? x.textContent?.trim()) === label)!
      .click();
    await fixture.whenStable();
  };
  await click('Gestiona el rol comunitari');
  expect((openFormModal() ?? root).querySelector('table')).toBeNull();
  const save = [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
    (x) => x.textContent?.trim() === 'Desa el rol',
  )!;
  expect(save.disabled).toBe(true);
  const role = (openFormModal() ?? root).querySelector<HTMLSelectElement>(
    '#platform-community-role',
  )!;
  role.value = 'administrator';
  role.dispatchEvent(new Event('change'));
  const reason = (openFormModal() ?? root).querySelector<HTMLTextAreaElement>(
    '#platform-role-reason',
  )!;
  reason.value = 'Nomenament global';
  reason.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  await click('Desa el rol');
  expect(post).toHaveBeenCalledWith(
    '/api/platform/communities/community-a/administrators/person-a',
    { version: 4, administrator: true, reason: 'Nomenament global' },
    'PUT',
  );
  expect((openFormModal() ?? root).querySelector('table')).not.toBeNull();
});
