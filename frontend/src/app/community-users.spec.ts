import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { CommunityUsers } from './community-users';
import { SessionService } from './session.service';
const person = {
  personId: 'person-a',
  personName: 'Persona fictícia',
  contactEmail: 'contact@example.test',
  userId: null,
  loginEmail: null,
  isEnabled: false,
  isAdministrator: false,
  version: 0,
  invitationId: null,
  invitationExpiresAt: null,
  invitationVersion: null,
  invitedEmail: null,
  isSelf: false,
};
async function setup(linked = false, administrator = false) {
  const data = linked
    ? {
        ...person,
        userId: 'user-a',
        loginEmail: 'login@example.test',
        isEnabled: true,
        isAdministrator: administrator,
        version: 3,
      }
    : person;
  const get = vi.fn(async (url: string) =>
    url.includes('?') ? { items: [data], hasNext: false } : data,
  );
  const post = vi.fn(async (_url: string, _body: object, _method?: string) => ({
    token: 'A'.repeat(64),
    expiresAt: '2026-12-11T12:00:00Z',
  }));
  TestBed.configureTestingModule({
    imports: [CommunityUsers],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(CommunityUsers);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => (b.getAttribute('aria-label') ?? b.textContent?.trim()) === label)!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const e = (openFormModal() ?? root).querySelector<
      HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement
    >(id)!;
    e.value = value;
    e.dispatchEvent(new Event(e.tagName === 'SELECT' ? 'change' : 'input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}
it('leaves a person without a user until explicitly issuing a person-bound invitation', async () => {
  const { root, post, click, fill } = await setup();
  expect((openFormModal() ?? root).textContent).toContain('Sense usuari');
  expect(post).not.toHaveBeenCalled();
  await click('Gestiona l’accés');
  await click('Convida la persona');
  await fill('#user-invite-email', 'access@example.test');
  await click('Crea la invitació');
  expect(post).toHaveBeenCalledExactlyOnceWith('/api/communities/community-a/invitations', {
    personId: 'person-a',
    email: 'access@example.test',
  });
  expect(
    (openFormModal() ?? root).querySelector<HTMLTextAreaElement>('#user-invitation-token')!.value,
  ).toBe('A'.repeat(64));
  expect((openFormModal() ?? root).querySelector('#user-access-status')).toBeNull();
});
it('changes only the linked account access with a version and required reason, preserving the person binding', async () => {
  const { root, post, click, fill } = await setup(true);
  await click('Gestiona l’accés');
  expect(
    (openFormModal() ?? root).querySelector<HTMLButtonElement>('button[type=submit]')!.disabled,
  ).toBe(true);
  await fill('#user-access-status', 'disabled');
  await fill('#user-access-reason', 'Baixa de prova');
  await click('Desa el canvi d’accés');
  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/users/person-a',
    { version: 3, enabled: false, reason: 'Baixa de prova' },
    'PUT',
  );
});
it('clears private invitation codes when switching community', async () => {
  const { fixture, root, click } = await setup();
  await click('Gestiona l’accés');
  await click('Convida la persona');
  await click('Crea la invitació');
  expect((openFormModal() ?? root).querySelector('#user-invitation-token')).not.toBeNull();
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect((openFormModal() ?? root).querySelector('#user-invitation-token')).toBeNull();
});

it('discards an old private token even after navigating away and returning to the same person', async () => {
  const { fixture, root, post, click } = await setup();
  await click('Gestiona l’accés');
  await click('Convida la persona');
  let resolve!: (value: { token: string; expiresAt: string }) => void;
  post.mockImplementationOnce(
    () =>
      new Promise((r) => {
        resolve = r;
      }),
  );
  await click('Crea la invitació');
  await click('Torna a usuaris');
  await click('Gestiona l’accés');
  await click('Convida la persona');
  resolve({ token: 'private-old-token', expiresAt: '2026-12-11T12:00:00Z' });
  await Promise.resolve();
  await Promise.resolve();
  await fixture.whenStable();
  expect((openFormModal() ?? root).querySelector('#user-invitation-token')).toBeNull();
});

it('keeps community administrator access read-only in local management', async () => {
  const { root, click, post } = await setup(true, true);
  await click('Gestiona l’accés');
  expect((openFormModal() ?? root).querySelector('#user-access-status')).toBeNull();
  expect((openFormModal() ?? root).textContent).toContain('Només un administrador global');
  expect(post).not.toHaveBeenCalled();
});

it('reloads embedded access when community changes even with the same person identifier', async () => {
  const { fixture, get } = await setup();
  fixture.componentRef.setInput('personId', 'person-a');
  await fixture.whenStable();
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith('/api/communities/community-b/users/person-a');
});

it('keeps access history reachable from the merged neighbours section', async () => {
  const { fixture, click, get, root } = await setup();
  fixture.componentRef.setInput('personId', 'person-a');
  await fixture.whenStable();
  get.mockResolvedValueOnce(person).mockResolvedValueOnce({ items: [], hasNext: false });
  await click('Historial d’accés');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/users/person-a/history?page=1&pageSize=50',
  );
  expect((openFormModal() ?? root).querySelector('#user-invite-email')).toBeNull();
  await click('Torna a l’accés digital');
  expect((openFormModal() ?? root).textContent).toContain('Convida la persona');
});
