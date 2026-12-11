import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { CommunityBoard } from './community-board';
import { SessionService } from './session.service';
const president = 'b0a00000-0000-4000-8000-000000000001';
const board = {
  id: 'revision-a',
  version: 1,
  confirmed: true,
  effectiveOn: '2026-12-01',
  at: '2026-12-01T12:00:00Z',
  reason: 'Initial board',
  actorUserId: 'admin-a',
  seats: [
    {
      roleId: president,
      name: 'President',
      isPresident: true,
      personId: 'person-a',
      personName: 'Persona sense usuari',
    },
  ],
};
async function setup(current = true) {
  const state = {
    version: current ? 1 : 0,
    today: '2026-12-08',
    current: current ? board : null,
    draft: null,
  };
  const get = vi.fn(async (url: string) =>
    url.includes('/people?')
      ? { items: [{ id: 'person-a', name: 'Persona sense usuari' }], hasNext: false }
      : url.includes('/history?')
        ? { items: [board], hasNext: false }
        : url.endsWith('/history/revision-a')
          ? board
          : state,
  );
  const post = vi.fn().mockResolvedValue(true);
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(CommunityBoard);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((x) => (x.getAttribute('aria-label') ?? x.textContent?.trim()) === label)!
      .click();
    await fixture.whenStable();
  };
  const fill = async (id: string, value: string) => {
    const e = (openFormModal() ?? root).querySelector<HTMLInputElement | HTMLTextAreaElement>(id)!;
    e.value = value;
    e.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}
it('permits a vacant president only as a draft and never removes the president role', async () => {
  const { root, post, click, fill } = await setup(false);
  await click('Prepara la junta');
  expect(
    (openFormModal() ?? root).querySelector('[aria-label="Retira el càrrec de l’esborrany"]'),
  ).toBeNull();
  await fill('#board-reason', 'Preparing the board');
  const confirm = [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')].find(
    (x) => x.textContent?.trim() === 'Confirma la junta',
  )!;
  expect(confirm.disabled).toBe(true);
  await click('Desa l’esborrany');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/board',
    expect.objectContaining({
      version: 0,
      confirm: false,
      seats: [{ roleId: president, name: 'President', personId: null }],
    }),
  );
});
it('lets an existing person without an account hold multiple roles and confirms one complete snapshot', async () => {
  const { fixture, root, post, click, fill } = await setup();
  await click('Prepara la junta');
  await click('Afegeix un càrrec');
  await fill('#board-role-name', 'Secretari');
  await click('Afegeix el càrrec');
  const secretary = [...(openFormModal() ?? root).querySelectorAll('tbody tr')].find((x) =>
    x.textContent?.includes('Secretari'),
  )!;
  (secretary.querySelector('[aria-label="Assigna titular"]') as HTMLButtonElement).click();
  await fixture.whenStable();
  await click('Cerca');
  await click('Assigna aquesta persona');
  await click('Edita el nom del càrrec');
  await fill('#board-role-name', 'Secretaria');
  await click('Desa el nom');
  await fill('#board-reason', 'Renewal');
  await click('Confirma la junta');
  const seats = post.mock.calls[0][1].seats;
  expect(seats).toHaveLength(2);
  expect(seats.every((x: { personId: string }) => x.personId === 'person-a')).toBe(true);
  expect((openFormModal() ?? root).querySelector('#board-reason')).toBeNull();
});
it('shows a historical board read-only instead of opening the current editor', async () => {
  const { root, click } = await setup();
  await click('Historial de càrrecs');
  await click('Visualitza aquesta junta');
  expect(root.textContent).toContain('Detall històric');
  expect(root.textContent).toContain('Persona sense usuari');
  expect((openFormModal() ?? root).querySelector('#board-reason')).toBeNull();
  expect((openFormModal() ?? root).querySelector('[aria-label="Assigna titular"]')).toBeNull();
});
it('clears the previous community board while loading another community', async () => {
  const { fixture, root, get } = await setup();
  let finish!: (value: unknown) => void;
  get.mockImplementationOnce(
    () =>
      new Promise((resolve) => {
        finish = resolve;
      }) as never,
  );
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect(root.textContent).not.toContain('Persona sense usuari');
  finish({ version: 0, today: '2026-12-08', current: null, draft: null });
  await fixture.whenStable();
  expect(root.textContent).toContain('Encara no s’ha confirmat cap junta');
});
