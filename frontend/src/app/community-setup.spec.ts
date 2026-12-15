import { HttpErrorResponse } from '@angular/common/http';
import { DeferBlockBehavior, TestBed } from '@angular/core/testing';
import { CommunitySetup, CommunitySetupState, SetupStep } from './community-setup';
import { SessionService } from './session.service';

const ids = [
  'general',
  'properties',
  'people',
  'coefficients',
  'board',
  'accounts',
  'categories',
  'rules',
  'budget',
  'dues',
  'invitations',
];
const required = new Set(['general', 'properties', 'coefficients']);

function state(
  overrides: Partial<CommunitySetupState> = {},
  done: string[] = [],
): CommunitySetupState {
  const steps: SetupStep[] = ids.map((id) => ({
    id,
    required: required.has(id),
    state: done.includes(id) ? 'Done' : 'Pending',
    count: done.includes(id) ? 1 : 0,
    missing: 0,
    detail: null,
  }));
  return {
    communityId: 'c1',
    status: 'Configuring',
    currentStep: 'general',
    skipped: [],
    version: 1,
    activatedAt: null,
    canActivate: false,
    steps,
    ...overrides,
  };
}

async function render(initial: CommunitySetupState, post: ReturnType<typeof vi.fn>) {
  let current = initial;
  const get = vi.fn(async (path: string) => {
    if (path === '/api/communities/c1/setup') return current;
    throw new Error('Unexpected GET ' + path);
  });
  TestBed.configureTestingModule({
    imports: [CommunitySetup],
    deferBlockBehavior: DeferBlockBehavior.Manual,
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(CommunitySetup);
  fixture.componentRef.setInput('community', {
    id: 'c1',
    name: 'Comunitat Pilot',
    canInvite: true,
    timeZoneId: 'Europe/Madrid',
    version: 1,
    setupStatus: 'Configuring',
  });
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const click = async (label: string) => {
    const button = [...root.querySelectorAll<HTMLButtonElement>('main button')].find(
      (item) => item.textContent?.trim() === label,
    );
    if (!button) throw new Error('Button not found: ' + label);
    button.click();
    await fixture.whenStable();
  };
  return {
    fixture,
    root,
    get,
    click,
    setCurrent: (value: CommunitySetupState) => (current = value),
    title: () => root.querySelector('h1')?.textContent?.trim(),
  };
}

describe('CommunitySetup', () => {
  it('resumes at the saved step', async () => {
    const view = await render(state({ currentStep: 'board' }, ['general', 'properties']), vi.fn());
    expect(view.title()).toBe('Junta');
    expect(view.root.textContent).toContain('2 de 11 passos fets');
    expect(view.root.querySelector('[role="progressbar"]')?.getAttribute('aria-valuenow')).toBe(
      '18',
    );
  });

  it('blocks Continue on a required step that is not done', async () => {
    const post = vi.fn();
    const view = await render(state({ currentStep: 'properties' }, ['general']), post);
    await view.click('Continua');
    expect(post).not.toHaveBeenCalled();
    expect(view.title()).toBe('Finques');
    expect(view.root.textContent).toContain('Completa aquest pas obligatori abans de continuar.');
  });

  it('skips a pending optional step and saves the next step', async () => {
    const initial = state({ currentStep: 'board' }, ['general', 'properties']);
    const post = vi.fn(async (_path: string, body: { currentStep: string; skipped: string[] }) =>
      state({ ...body, version: 2 }, ['general', 'properties']),
    );
    const view = await render(initial, post);
    await view.click('Ajorna i continua');
    expect(post).toHaveBeenCalledWith(
      '/api/communities/c1/setup',
      { version: 1, currentStep: 'accounts', skipped: ['board'] },
      'PUT',
    );
    expect(view.title()).toBe('Comptes bancaris');
  });

  it('reloads the latest state after a version conflict', async () => {
    const post = vi.fn(async () => {
      throw new HttpErrorResponse({ status: 409 });
    });
    const view = await render(state({ currentStep: 'general' }, ['general']), post);
    view.setCurrent(state({ currentStep: 'people', version: 5 }, ['general', 'properties']));
    await view.click('Continua');
    expect(view.title()).toBe('Persones i titularitats');
    expect(view.root.textContent).toContain('S’ha recuperat l’estat més recent.');
  });

  it('activates after confirmation and emits activated', async () => {
    const ready = state({ currentStep: 'summary', canActivate: true, version: 3 }, [
      'general',
      'properties',
      'coefficients',
    ]);
    const post = vi.fn(async () => ({ ...ready, status: 'Active' as const }));
    const view = await render(ready, post);
    const activated = vi.fn();
    view.fixture.componentInstance.activated.subscribe(activated);
    expect(view.title()).toBe('Resum i activació');
    await view.click('Activa la comunitat');
    expect(post).not.toHaveBeenCalled();
    await view.click('Confirma l’activació');
    expect(post).toHaveBeenCalledWith('/api/communities/c1/setup/activate', { version: 3 });
    expect(activated).toHaveBeenCalledTimes(1);
  });

  it('lists the required steps still missing on the summary', async () => {
    const view = await render(state({ currentStep: 'summary' }, ['general']), vi.fn());
    expect(view.root.textContent).toContain(
      'Per activar la comunitat cal completar aquests passos obligatoris:',
    );
    expect(view.root.textContent).not.toContain('Activa la comunitat');
  });
});
