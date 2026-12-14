import { TestBed } from '@angular/core/testing';
import { CategoryCatalog } from './category-catalog';
import { SessionService } from './session.service';

async function setup(global = false) {
  const group = { id: 'g', name: 'Serveis', active: true, version: 1, groupId: null };
  const items = [
    group,
    ...['Aigua', 'Gas', 'Electricitat'].map((name, i) => ({
      ...group,
      name,
      id: String(i),
      groupId: 'g',
    })),
  ];
  const get = vi
    .fn()
    .mockResolvedValue({
      items,
      existing: [{ name: 'Consum elèctric', templateId: '2' }, { name: ' GAS ' }],
    });
  const post = vi.fn().mockResolvedValue({ created: 1, skipped: 0 });
  await TestBed.configureTestingModule({
    imports: [CategoryCatalog],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(CategoryCatalog);
  if (!global) fixture.componentRef.setInput('communityId', 'local');
  fixture.detectChanges();
  const c = fixture.componentInstance;
  await vi.waitFor(() => expect(c['ready']()).toBe(true));
  return { c, post, get };
}
it('selects a group without recreating linked templates or normalized names', async () => {
  const { c, post } = await setup();
  const rows = c['rows']();
  c['toggle'](rows);
  expect(rows.map((r) => r.selected.value)).toEqual([true, false, false]);
  rows[0].name.setValue('Aigua freda');
  expect(post).not.toHaveBeenCalled();
  await c['submit']();
  expect(post).toHaveBeenCalledWith('/api/communities/local/expense-categories/import', [
    { name: 'Aigua freda', templateId: '0', version: 1 },
  ]);
});
it('previews a file separately, rejects blanks and omits repeated names', async () => {
  const { c, post } = await setup();
  c['tab'].set(1);
  post.mockResolvedValueOnce([{ name: 'Piscina' }, { name: 'piscina' }]);
  await c['preview']({ files: [new File(['test'], 'test.csv')] } as unknown as HTMLInputElement);
  expect(c['selection'].copies).toEqual([]);
  c['toggle'](c['rows']());
  expect(c['selection'].skipped).toBe(1);
  c['rows']()[0].name.setValue(' ');
  await c['submit']();
  expect(post).toHaveBeenCalledTimes(1);
  c['tab'].set(0);
  expect(c['selection'].copies).toEqual([]);
});
it('uses the global endpoint with the original version for edits', async () => {
  const { c, post } = await setup(true);
  c['edit'](c['groups']()[0]);
  c['active'].setValue(false);
  await c['save']();
  expect(post).toHaveBeenCalledWith('/api/category-templates', {
    id: 'g',
    groupId: null,
    version: 1,
    name: 'Serveis',
    active: false,
  });
});
