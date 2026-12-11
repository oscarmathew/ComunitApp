import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { People } from './people';
import { Properties } from './properties';
import { SessionService } from './session.service';

afterEach(() => vi.unstubAllGlobals());

for (const { component, field, record, createLabel, path } of [
  {
    component: People,
    field: '#person-name',
    record: { id: 'existing', name: 'Anna', email: null, version: 3 },
    createLabel: 'Afegeix una persona',
    path: 'people',
  },
  {
    component: Properties,
    field: '#property-name',
    record: { id: 'existing', name: 'Local', kind: 'Commercial', version: 3 },
    createLabel: 'Afegeix una finca',
    path: 'properties',
  },
]) {
  it.each([
    { desktop: true, panel: 'dialog-content' },
    { desktop: false, panel: 'sheet-content' },
  ])(`${path}: saves edits and cancels creation in $panel`, async ({ desktop, panel }) => {
    vi.stubGlobal('matchMedia', () => ({
      matches: desktop,
      addListener: () => undefined,
      removeListener: () => undefined,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }));
    const post = vi.fn().mockResolvedValue(null);
    TestBed.configureTestingModule({
      imports: [component],
      providers: [
        {
          provide: SessionService,
          useValue: {
            get: async (url: string) =>
              url.includes('/ownerships?')
                ? { items: [], hasNext: false }
                : url.endsWith('/coefficient')
                  ? { value: null, model: 'Percentage', policyVersion: 0 }
                  : [record],
            post,
          },
        },
      ],
    });
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent<People | Properties>(component);
    fixture.componentRef.setInput('communityId', 'community-a');
    fixture.componentRef.setInput('canEdit', true);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    const button = (text: string) =>
      [...root.querySelectorAll<HTMLButtonElement>('button')].find(
        (item) => item.textContent?.trim() === text,
      );
    expect(openFormModal()).toBeNull();
    expect(button(createLabel)).toBeDefined();
    if (path === 'properties') {
      root
        .querySelector<HTMLButtonElement>('tbody button[aria-label="Visualitza la finca"]')!
        .click();
      await fixture.whenStable();
      button('Edita les dades de la finca')!.click();
    } else root.querySelector<HTMLButtonElement>('tbody button[aria-label^="Edita"]')!.click();
    await fixture.whenStable();
    expect(openFormModal()?.getAttribute('data-slot')).toBe(panel);
    expect(openFormModal()?.querySelector<HTMLInputElement>(field)?.value).toBe(record.name);
    expect(button(createLabel)).toBeUndefined();
    const input = openFormModal()!.querySelector<HTMLInputElement>(field)!;
    input.value = 'Updated';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    input.closest('form')!.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await fixture.whenStable();
    expect(post).toHaveBeenCalledWith(
      `/api/communities/community-a/${path}/existing`,
      expect.objectContaining({ name: 'Updated', version: 3 }),
      'PUT',
    );
    expect(openFormModal()).toBeNull();
    button(createLabel)!.click();
    await fixture.whenStable();
    expect(openFormModal()?.querySelector<HTMLInputElement>(field)?.value).toBe('');
    [...openFormModal()!.querySelectorAll('button')]
      .find((item) => item.textContent?.trim() === 'Cancel·la')!
      .click();
    await fixture.whenStable();
    expect(openFormModal()).toBeNull();
    expect(post).toHaveBeenCalledTimes(1);
  });
}
