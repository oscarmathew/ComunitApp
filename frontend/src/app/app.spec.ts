import { openFormModal } from './shared/form-modal/form-modal.testing';
import { provideLocationMocks } from '@angular/common/testing';
import { Router, provideRouter } from '@angular/router';
import { routes } from './app.routes';
import { SessionService } from './session.service';
import { DeferBlockBehavior, DeferBlockState, TestBed } from '@angular/core/testing';
import { App } from './app';

beforeEach(() =>
  TestBed.configureTestingModule({ providers: [provideRouter(routes), provideLocationMocks()] }),
);

afterEach(() => localStorage.removeItem('comunitapp.ui.last-community'));

describe('Community shell', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [App],
      providers: [
        {
          provide: SessionService,
          useValue: {
            get: async () => [],
            capabilities: async () => ({ canCreateCommunity: false }),
            communities: async () => [
              { id: 'demo-a', name: 'Comunitat de mostra A' },
              { id: 'demo-b', name: 'Comunitat de mostra B' },
            ],
            changeSession: async () => {},
          },
        },
      ],
    });
  });
  const preferenceKey = 'comunitapp.ui.last-community';

  afterEach(() => localStorage.removeItem(preferenceKey));

  it('updates the displayed community when the selection changes', async () => {
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    const select = root.querySelector('select')!;
    select.value = 'demo-b';
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();

    expect(root.querySelector('#selected')?.textContent).toContain('Comunitat de mostra B');
    expect(localStorage.getItem(preferenceKey)).toBe('demo-b');
  });

  it.each([
    ['demo-b', 'demo-b', 'Comunitat de mostra B'],
    ['unknown', 'demo-a', 'Comunitat de mostra A'],
  ])('restores a valid stored community and falls back for %s', async (saved, expected, name) => {
    localStorage.setItem(preferenceKey, saved);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;

    expect(root.querySelector('select')?.value).toBe(expected);
    expect(root.querySelector('#selected')?.textContent).toContain(name);
  });

  it('opens the mobile menu and exposes its expanded state', async () => {
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    const button = root.querySelector('button')!;
    button.click();
    await fixture.whenStable();

    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(root.querySelector('#sidebar')?.classList.contains('hidden')).toBe(false);
  });
});

it('only exposes member sections when local administration is unavailable', async () => {
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      {
        provide: SessionService,
        useValue: {
          communities: async () => [
            { id: 'member-community', name: 'Member community', canInvite: false },
          ],
          capabilities: async () => ({ canCreateCommunity: false }),
          get: async () => [],
        },
      },
    ],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();
  const nav: HTMLElement = fixture.nativeElement.querySelector('nav');
  await TestBed.inject(Router).navigateByUrl('/?section=settings&community=member-community');
  await fixture.whenStable();
  expect(fixture.nativeElement.querySelector('h1')?.textContent).toBe('Inici');
  expect(nav.textContent).toContain('Finques');
  expect(fixture.nativeElement.textContent).toContain('Accepta una invitació');
  expect(nav.textContent).not.toContain('Usuaris');
  expect(nav.textContent).not.toContain('Veïns');
  expect(nav.textContent).not.toContain('Economia');
  expect(nav.textContent).not.toContain('Comunitats');
  expect(fixture.nativeElement.querySelector('nav[aria-label="Administració global"]')).toBeNull();
  expect(fixture.nativeElement.querySelector('app-people')).toBeNull();
  expect(
    fixture.nativeElement.querySelector('button[aria-label="Configuració de la comunitat"]'),
  ).toBeNull();
});

it('keeps the landing page free of section shortcuts and moves account security to its own section', async () => {
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      {
        provide: SessionService,
        useValue: {
          communities: async () => [
            { id: 'admin-community', name: 'Admin community', canInvite: true },
          ],
          capabilities: async () => ({ canCreateCommunity: false }),
          get: async (path: string) =>
            path === '/api/session/two-factor/status'
              ? { enabled: false, recoveryCodesLeft: 0 }
              : [],
        },
      },
    ],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const main = root.querySelector('#main')!;
  expect(root.querySelector('h1')?.textContent).toBe('Inici');
  expect(main.querySelector('app-account-security')).toBeNull();
  expect(main.querySelector('app-preferred-contacts')).toBeNull();
  expect(main.querySelector('button[aria-label="Finques"]')).toBeNull();
  expect(main.querySelector('button[aria-label="Economia"]')).toBeNull();
  const scopedNav = root.querySelector('nav[aria-label="Navegació de la comunitat"]')!;
  expect(scopedNav.textContent).not.toContain('Seguretat del compte');
  [...root.querySelectorAll<HTMLButtonElement>('aside button')]
    .find((button) => button.textContent?.trim() === 'Seguretat del compte')!
    .click();
  await fixture.whenStable();
  expect(root.querySelector('h1')?.textContent).toBe('Seguretat del compte');
  expect(root.querySelector('app-account-security')).not.toBeNull();
});

it('leaves the people section when switching to a community without administration access', async () => {
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      {
        provide: SessionService,
        useValue: {
          communities: async () => [
            { id: 'admin-community', name: 'Admin community', canInvite: true },
            { id: 'member-community', name: 'Member community', canInvite: false },
          ],
          capabilities: async () => ({ canCreateCommunity: false }),
          get: async () => [],
        },
      },
    ],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const people = [...root.querySelectorAll<HTMLButtonElement>('nav button')].find((button) =>
    button.textContent?.includes('Veïns'),
  )!;
  people.click();
  await fixture.whenStable();
  expect(root.querySelector('app-people')).not.toBeNull();
  const select = root.querySelector<HTMLSelectElement>('#community')!;
  select.value = 'member-community';
  select.dispatchEvent(new Event('change'));
  await fixture.whenStable();
  expect(root.querySelector('app-people')).toBeNull();
  expect(root.querySelector('h1')?.textContent).toBe('Inici');
  localStorage.removeItem('comunitapp.ui.last-community');
});

it('separates community viewing, editing and creation into exclusive modes', async () => {
  localStorage.removeItem('comunitapp.ui.last-community');
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      {
        provide: SessionService,
        useValue: {
          communities: async () => [
            {
              id: 'admin',
              name: 'Existing community',
              canInvite: true,
              timeZoneId: 'Europe/Madrid',
              version: 1,
            },
          ],
          capabilities: async () => ({ canCreateCommunity: true }),
          get: async () => [],
        },
      },
    ],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const click = async (label: string) => {
    [...(openFormModal() ?? root).querySelectorAll<HTMLButtonElement>('button')]
      .find(
        (button) => (button.getAttribute('aria-label') ?? button.textContent?.trim()) === label,
      )!
      .click();
    await fixture.whenStable();
  };
  root
    .querySelector<HTMLButtonElement>('button[aria-label="Configuració de la comunitat"]')!
    .click();
  await fixture.whenStable();
  expect(root.querySelector('h1')?.textContent).toBe('Configuració');
  expect(root.querySelector('app-community-form')).toBeNull();
  await click('Edita la comunitat');
  expect((openFormModal() ?? root).querySelectorAll('app-community-form')).toHaveLength(1);
  expect(
    (openFormModal() ?? root).querySelector<HTMLInputElement>('#edit-community-name')?.value,
  ).toBe('Existing community');
  expect((openFormModal() ?? root).querySelector('#create-community-name')).toBeNull();
  await click('Cancel·la');
  expect(root.querySelector('app-community-form')).toBeNull();
  const scopedNav = root.querySelector('nav[aria-label="Navegació de la comunitat"]')!;
  expect(scopedNav.textContent).not.toContain('Comunitats');
  expect(root.querySelector('#main')?.textContent).not.toContain('Crea una comunitat');
  await click('Comunitats');
  expect(root.querySelector('h1')?.textContent).toBe('Comunitats');
  expect(root.querySelector('#main')?.textContent).not.toContain('Edita la comunitat');
  await click('Crea una comunitat');
  expect((openFormModal() ?? root).querySelectorAll('app-community-form')).toHaveLength(1);
  expect(
    (openFormModal() ?? root).querySelector<HTMLInputElement>('#create-community-name')?.value,
  ).toBe('');
  expect((openFormModal() ?? root).querySelector('#edit-community-name')).toBeNull();
});

describe('Community setup gate', () => {
  const configure = (canInvite: boolean) =>
    TestBed.configureTestingModule({
      imports: [App],
      deferBlockBehavior: DeferBlockBehavior.Manual,
      providers: [
        {
          provide: SessionService,
          useValue: {
            communities: async () => [
              {
                id: 'new',
                name: 'Comunitat nova',
                canInvite,
                timeZoneId: 'Europe/Madrid',
                version: 1,
                setupStatus: 'Configuring',
              },
            ],
            capabilities: async () => ({ canCreateCommunity: false }),
            get: async (path: string) =>
              path === '/api/communities/new/setup'
                ? {
                    communityId: 'new',
                    status: 'Configuring',
                    currentStep: 'general',
                    skipped: [],
                    version: 1,
                    activatedAt: null,
                    canActivate: false,
                    steps: [
                      {
                        id: 'general',
                        required: true,
                        state: 'Done',
                        count: 1,
                        missing: 0,
                        detail: null,
                      },
                    ],
                  }
                : [],
          },
        },
      ],
    });

  it('shows the onboarding wizard instead of the shell to administrators', async () => {
    configure(true);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const [wizard] = await fixture.getDeferBlocks();
    await wizard.render(DeferBlockState.Complete);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    expect(root.querySelector('app-community-setup')?.textContent).toContain('Comunitat nova');
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('Dades generals');
    expect(root.querySelector('nav[aria-label="Navegació de la comunitat"]')).toBeNull();
  });

  it('tells members that the community is still being set up', async () => {
    configure(false);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    expect(root.querySelector('app-community-setup')).toBeNull();
    expect(root.textContent).toContain('Aquesta comunitat encara s’està configurant.');
    expect(root.querySelector('nav[aria-label="Navegació de la comunitat"]')).toBeNull();
  });
});
