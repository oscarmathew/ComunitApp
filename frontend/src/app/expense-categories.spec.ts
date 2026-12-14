import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { ExpenseCategories } from './expense-categories';
import { SessionService } from './session.service';
const category = { id: 'category-a', name: 'Aigua', description: 'Subministrament', version: 2 };
const page = { items: [category], page: 1, pageSize: 50, hasNext: false };
async function setup() {
  const get = vi.fn().mockResolvedValue(page);
  const post = vi.fn().mockResolvedValue(null);
  TestBed.configureTestingModule({
    imports: [ExpenseCategories],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(ExpenseCategories);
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
    const input = openFormModal()!.querySelector<HTMLInputElement>(id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, click, fill };
}
it('lists categories in a semantic table and separates creation from the list', async () => {
  const { root, click, fill, post } = await setup();
  expect(root.querySelector('table')).not.toBeNull();
  expect(openFormModal()).toBeNull();
  await click('Afegeix una categoria');
  expect(root.querySelector('table')).not.toBeNull();
  expect(openFormModal()!.querySelector<HTMLButtonElement>('button[type=submit]')!.disabled).toBe(
    true,
  );
  await fill('#category-name', 'Electricitat');
  await fill('#category-reason', 'Alta');
  await click('Desa la categoria');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/expense-categories',
    { name: 'Electricitat', description: null, reason: 'Alta', version: 0 },
    'POST',
  );
  expect(openFormModal()).toBeNull();
  expect(root.querySelector('table')).not.toBeNull();
});
it('prefills an edit and cancelling never opens a blank creation form', async () => {
  const { root, click, post } = await setup();
  await click('Edita la categoria');
  expect(openFormModal()!.querySelector<HTMLInputElement>('#category-name')!.value).toBe('Aigua');
  expect(root.querySelector('table')).not.toBeNull();
  await click('Cancel·la');
  expect(openFormModal()).toBeNull();
  expect(root.querySelector('table')).not.toBeNull();
  expect(post).not.toHaveBeenCalled();
});
it('submits the loaded version and retains edits with an explicit duplicate-name message', async () => {
  const { click, fill, post } = await setup();
  await click('Edita la categoria');
  await fill('#category-name', 'Gas');
  await fill('#category-reason', 'Canvi');
  post.mockRejectedValue(
    new HttpErrorResponse({
      status: 400,
      error: { code: 'validation.failed', errors: { name: ['expenseCategory.name.duplicate'] } },
    }),
  );
  await click('Desa la categoria');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/expense-categories/category-a',
    { name: 'Gas', description: 'Subministrament', reason: 'Canvi', version: 2 },
    'PUT',
  );
  expect(openFormModal()?.querySelector('[role=alert]')?.textContent).toContain(
    'Ja hi ha una categoria',
  );
  expect(openFormModal()!.querySelector<HTMLInputElement>('#category-name')!.value).toBe('Gas');
});
it('shows immutable name and description snapshots in read-only history', async () => {
  const { root, get, click } = await setup();
  get.mockResolvedValue({
    items: [
      {
        id: 'revision-a',
        name: 'Nom anterior',
        description: 'Descripció anterior',
        version: 1,
        reason: 'Alta inicial',
        changedByName: 'admin@example.test',
        changedAt: '2026-12-07T10:00:00Z',
      },
    ],
    page: 1,
    pageSize: 50,
    hasNext: false,
  });
  await click('Historial de la categoria');
  expect(openFormModal()).toBeNull();
  expect(root.textContent).toContain('Nom anterior');
  expect(root.textContent).toContain('Descripció anterior');
  expect(root.textContent).toContain('Alta inicial');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/expense-categories/category-a/history?page=1&pageSize=50',
  );
});
it('clears unfinished editing and discards late results after a community switch', async () => {
  const { fixture, root, get, click } = await setup();
  let resolve!: (data: unknown) => void;
  get.mockReturnValueOnce(new Promise((r) => (resolve = r)));
  root.querySelector<HTMLButtonElement>('button[aria-label="Actualitza la taula"]')!.click();
  fixture.detectChanges();
  get.mockResolvedValue({
    items: [{ ...category, id: 'b', name: 'Comunitat B', description: null }],
    page: 1,
    pageSize: 50,
    hasNext: false,
  });
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  resolve(page);
  await fixture.whenStable();
  expect(root.textContent).toContain('Comunitat B');
  expect(root.textContent).not.toContain('Subministrament');
  await click('Edita la categoria');
  fixture.componentRef.setInput('communityId', 'community-c');
  await fixture.whenStable();
  expect(openFormModal()).toBeNull();
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('/community-c/expense-categories'));
});
