import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { People } from './people';
import { SessionService } from './session.service';

it('creates a person without requiring an email or account', async () => {
  const post = vi.fn().mockResolvedValue(null);
  const get = vi.fn().mockResolvedValue([]);
  TestBed.configureTestingModule({
    imports: [People],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(People);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('canEdit', true);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  [...root.querySelectorAll<HTMLButtonElement>('button')]
    .find((button) => button.textContent?.includes('Afegeix una persona'))!
    .click();
  await fixture.whenStable();
  const name = openFormModal()!.querySelector<HTMLInputElement>('#person-name')!;
  name.value = 'Example person';
  name.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  name.closest('form')!.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
  await fixture.whenStable();
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community-a/people/',
    { name: 'Example person', email: '', version: 1 },
    'POST',
  );
});

it('hides the editing form without administration capability', async () => {
  TestBed.configureTestingModule({
    imports: [People],
    providers: [{ provide: SessionService, useValue: { get: async () => [] } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(People);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  expect(fixture.nativeElement.querySelector('#person-name')).toBeNull();
  expect(fixture.nativeElement.querySelector('form[role="search"]')).not.toBeNull();
});

it('submits a server search without submitting the editing form', async () => {
  const get = vi
    .fn()
    .mockResolvedValueOnce([
      { id: 'a', name: 'Anna', email: null, version: 1 },
      { id: 'b', name: 'Bernat', email: null, version: 1 },
    ])
    .mockResolvedValueOnce([{ id: 'a', name: 'Anna', email: null, version: 1 }]);
  const post = vi.fn();
  TestBed.configureTestingModule({
    imports: [People],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(People);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('canEdit', true);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  expect(root.querySelector('tbody')?.textContent).toContain('Bernat');
  const search = root.querySelector<HTMLInputElement>('#people-search')!;
  search.value = 'Anna';
  search.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  search.closest('form')!.querySelector<HTMLButtonElement>('button')!.click();
  await fixture.whenStable();
  expect(root.querySelector('tbody')?.textContent).toContain('Anna');
  expect(root.querySelector('tbody')?.textContent).not.toContain('Bernat');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/people/?page=1&pageSize=50&window=true&sortBy=name&descending=false&search=Anna&includeArchived=false',
  );
  expect(post).not.toHaveBeenCalled();
});

it('ignores a late archive completion after switching community', async () => {
  let finish!: (value: unknown) => void;
  const row = {
    id: 'person-a',
    name: 'Old community person',
    email: null,
    version: 1,
    isArchived: false,
  };
  const get = vi.fn(async (path: string) => (path.includes('community-a') ? [row] : []));
  const post = vi.fn(
    () =>
      new Promise((resolve) => {
        finish = resolve;
      }),
  );
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(People);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('canEdit', true);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  expect(root.textContent).toContain('Old community person');
  root.querySelector<HTMLButtonElement>('[title="Edita la persona"]')!.click();
  await fixture.whenStable();
  const reason = openFormModal()!.querySelector<HTMLTextAreaElement>('#person-archive-reason')!;
  reason.value = 'Moving away';
  reason.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  [...openFormModal()!.querySelectorAll<HTMLButtonElement>('button')]
    .find((x) => x.textContent?.trim() === 'Arxiva la persona')!
    .click();
  await fixture.whenStable();
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  finish(null);
  await Promise.resolve();
  await fixture.whenStable();
  expect(openFormModal()).toBeNull();
  expect(root.textContent).not.toContain('Persona arxivada.');
  expect(root.textContent).not.toContain('Old community person');
});
