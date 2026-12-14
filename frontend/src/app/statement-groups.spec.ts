import { TestBed } from '@angular/core/testing';
import { AppNavigation } from './app-navigation';
import { SessionService } from './session.service';
import { Candidate, groupRows, StatementGroups } from './statement-groups';

const row: Candidate = {
  id: 'a',
  batchId: 'one',
  date: '2026-02-01',
  description: 'Rebut',
  emitter: 'Prova',
  version: 1,
  amount: '-0.10',
  hint: 'Aigua',
  guidance: null,
  possibleMatch: false,
  canGroup: true,
};
const other = { ...row, id: 'b', batchId: 'two', amount: '-0.20', date: '2026-03-01' };
const match = { ...row, id: 'c', possibleMatch: true, canGroup: false };
const credit = { ...row, id: 'd', amount: '1', canGroup: false };

it('groups across batches using exact cents, separating credits, concepts and issuers', () => {
  const groups = groupRows([
    row,
    other,
    match,
    credit,
    { ...row, emitter: null },
    { ...row, description: 'Altre' },
  ]);
  expect(groups.length).toBe(4);
  expect(groups[0].total).toBe(-40n);
  expect(groups[0].eligible).toEqual([row, other]);
  expect(groups.find((g) => g.first === credit)?.eligible).toEqual([]);
});

async function setup() {
  const post = vi.fn().mockResolvedValue(1);
  const get = vi.fn(async (path: string) => {
    if (path.includes('statement-groups')) return { items: [row, other, match, credit], page: 1 };
    if (path.includes('bank-accounts')) return { items: [{ id: 'bank', name: 'Compte' }] };
    if (path.includes('expense-categories'))
      return {
        items: [
          { id: 'water', name: 'Aigua' },
          { id: 'other', name: 'Altres' },
        ],
      };
    return { categorySuggestion: { id: 'other', name: 'Altres', source: 'Rule' } };
  });
  await TestBed.configureTestingModule({
    imports: [StatementGroups],
    providers: [
      { provide: AppNavigation, useValue: {} },
      { provide: SessionService, useValue: { get, post } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(StatementGroups);
  fixture.componentRef.setInput('communityId', 'community');
  fixture.detectChanges();
  await fixture.whenStable();
  const component = fixture.componentInstance;
  await vi.waitFor(() => expect(component['groups']()).toHaveLength(2));
  const group = component['groups']()[0];
  return { component, group, post };
}
it('requires confirmation, excludes possible matches and retries the same selection', async () => {
  const { component, group, post } = await setup();
  await component['open'](group);
  expect(component['category']()).toBe('other');
  component['selectAll'](group);
  expect(component['total']()).toBe(30n);
  component['toggle'](row, false);
  component['toggle'](match, true);
  component['choose']('water');
  await component['save']();
  expect(post).not.toHaveBeenCalled();
  component['confirm']();
  post.mockRejectedValueOnce(new Error('offline'));
  await component['save']();
  expect(component['confirming']()).toBe(true);
  await component['save']();
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post.mock.calls[0][0]).toBe(
    '/api/communities/community/bank-accounts/bank/statement-groups',
  );
  expect(post.mock.calls[0][1]).toMatchObject({
    categoryId: 'water',
    rows: [{ id: 'b', version: 1 }],
  });
  expect(component['selected']()).toEqual([]);
});
it('does not overwrite manual choices or leak selections into another group', async () => {
  const { component, group } = await setup();
  const opening = component['open'](group);
  component['choose']('water');
  await opening;
  expect(component['category']()).toBe('water');
  component['selectAll'](group);
  await component['open'](component['groups']()[1]);
  expect(component['selected']()).toEqual([]);
  expect(component['category']()).toBe('');
  component['confirm']();
  expect(component['confirming']()).toBe(false);
});
