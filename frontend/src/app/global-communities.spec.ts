import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { GlobalCommunities } from './global-communities';
import { SessionService } from './session.service';
const row = {
  id: 'community-a',
  name: 'Example community',
  timeZoneId: 'UTC',
  canInvite: false,
  version: 1,
};
async function setup() {
  const get = vi.fn().mockResolvedValue({ items: [row], page: 1, pageSize: 50, hasNext: false });
  const post = vi.fn().mockResolvedValue({ id: 'new-community' });
  TestBed.configureTestingModule({
    imports: [GlobalCommunities],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(GlobalCommunities);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => (b.getAttribute('aria-label') ?? b.textContent?.trim()) === label)!
      .click();
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click };
}
it('opens a selected community explicitly without exposing local editing in the global table', async () => {
  const { fixture, root, click } = await setup();
  const opened = vi.fn();
  fixture.componentInstance.opened.subscribe(opened);
  expect((openFormModal() ?? root).querySelector('table')).not.toBeNull();
  expect(root.textContent).not.toContain('Edita la comunitat');
  await click('Obre la comunitat');
  expect(opened).toHaveBeenCalledWith(row);
});
it('creates within global administration and returns to the catalog without entering a community', async () => {
  const { fixture, root, post, click } = await setup();
  const opened = vi.fn();
  const changed = vi.fn();
  fixture.componentInstance.opened.subscribe(opened);
  fixture.componentInstance.changed.subscribe(changed);
  await click('Crea una comunitat');
  expect((openFormModal() ?? root).querySelector('table')).toBeNull();
  const input = (openFormModal() ?? root).querySelector<HTMLInputElement>(
    '#create-community-name',
  )!;
  input.value = 'New community';
  input.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  await click('Desa');
  expect(post).toHaveBeenCalledWith(
    '/api/communities',
    expect.objectContaining({ name: 'New community' }),
    'POST',
  );
  expect(changed).toHaveBeenCalledOnce();
  expect(opened).not.toHaveBeenCalled();
  expect((openFormModal() ?? root).querySelector('#create-community-name')).toBeNull();
  expect((openFormModal() ?? root).querySelector('table')).not.toBeNull();
});

it('opens role management within the global catalog', async () => {
  const { root, click } = await setup();
  await click('Administradors de comunitat');
  expect((openFormModal() ?? root).querySelector('app-community-administrators')).not.toBeNull();
  expect(root.textContent).toContain('Només els administradors globals');
});
