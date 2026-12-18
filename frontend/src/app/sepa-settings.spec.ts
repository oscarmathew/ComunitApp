import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { SepaSettings, SepaSettingsState } from './sepa-settings';
import { SessionService } from './session.service';
import { openFormModal } from './shared/form-modal/form-modal.testing';

const empty: SepaSettingsState = {
  version: 0,
  bankAccountId: null,
  bankAccountName: null,
  creditorName: null,
  creditorIdentifier: null,
  presenterName: null,
  presenterIdentifier: null,
  maskedIban: null,
  updatedBy: null,
  updatedAt: null,
};

const saved: SepaSettingsState = {
  version: 2,
  bankAccountId: 'account-1',
  bankAccountName: 'Compte principal',
  creditorName: 'Comunitat de prova',
  creditorIdentifier: 'ES37000A00000000',
  presenterName: null,
  presenterIdentifier: null,
  maskedIban: '•••• 9022',
  updatedBy: 'admin-a',
  updatedAt: '2026-12-17T09:00:00Z',
};

const accounts = {
  items: [
    { id: 'account-1', name: 'Compte principal' },
    { id: 'account-2', name: 'Compte secundari', isPreferred: true },
  ],
  hasNext: false,
};

async function setup(
  initial: SepaSettingsState | ((url: string) => Promise<SepaSettingsState>) = saved,
) {
  let state = typeof initial === 'function' ? null : initial;
  const get = vi.fn((url: string) => {
    if (url.includes('/bank-accounts?')) return Promise.resolve(accounts);
    if (url.includes('/sepa-settings/schedules/'))
      return Promise.resolve({
        accountId: 'account-1',
        accountName: 'Compte principal',
        version: 0,
        terms: null,
        check: null,
      });
    return typeof initial === 'function' ? initial(url) : Promise.resolve(state);
  });
  const post = vi.fn(async () => {
    state = { ...saved, version: (state?.version ?? 0) + 1 };
    return state;
  });
  TestBed.configureTestingModule({
    imports: [SepaSettings],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(SepaSettings);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  const root = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };
  await settle();
  const scope = () => openFormModal() ?? root;
  const button = (label: string) =>
    [...scope().querySelectorAll<HTMLButtonElement>('button')].find(
      (item) => item.textContent?.trim() === label,
    )!;
  const click = async (label: string) => {
    button(label).click();
    await settle();
  };
  const field = <T extends HTMLInputElement | HTMLSelectElement>(id: string) =>
    scope().querySelector<T>(id)!;
  const fill = async (id: string, value: string) => {
    const element = field(id);
    element.value = value;
    element.dispatchEvent(new Event(element instanceof HTMLSelectElement ? 'change' : 'input'));
    await fixture.whenStable();
  };
  return {
    fixture,
    root,
    get,
    post,
    settle,
    button,
    click,
    field,
    fill,
    setState: (value: SepaSettingsState) => (state = value),
  };
}

it('shows only the masked collection account of the current profile', async () => {
  const { root, get } = await setup();
  expect(get).toHaveBeenCalledWith('/api/communities/community-a/sepa-settings');
  expect(get).toHaveBeenCalledWith(
    '/api/communities/community-a/bank-accounts?window=true&pageSize=100&page=1',
  );
  expect(root.textContent).toContain('Versió 2');
  expect(root.textContent).toContain('ES37000A00000000');
  expect(root.textContent).toContain('Compte principal · •••• 9022');
  expect(root.textContent).toContain('No indicat');
  expect(root.textContent).not.toContain('ES44');
  expect(get).toHaveBeenCalledWith(
    '/api/communities/community-a/sepa-settings/schedules/account-1',
  );
  expect(root.textContent).toContain('Terminis del banc');
});

it('asks for the collection account before the bank terms', async () => {
  const { root, get } = await setup(empty);
  expect(root.textContent).not.toContain('Terminis del banc');
  expect(get.mock.calls.some(([url]) => url.includes('/schedules/'))).toBe(false);
});

it('requires the IBAN for the first profile and sends normalized values', async () => {
  const { root, post, button, click, fill, field } = await setup(empty);
  expect(root.textContent).toContain('Pendent de configurar');
  await click('Configura el creditor');
  await fill('#sepa-settings-account', 'account-1');
  await fill('#sepa-settings-name', '  Comunitat de prova ');
  await fill('#sepa-settings-identifier', 'es37000a00000000');
  expect(field<HTMLInputElement>('#sepa-settings-iban').required).toBe(true);
  expect(button('Desa la configuració').disabled).toBe(true);

  await fill('#sepa-settings-presenter', 'Gestoria');
  expect(button('Desa la configuració').disabled).toBe(true);
  await fill('#sepa-settings-presenter', '');
  await fill('#sepa-settings-iban', ' ES4421000418499090909022 ');
  expect(button('Desa la configuració').disabled).toBe(false);
  await click('Desa la configuració');

  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/sepa-settings',
    {
      expectedVersion: 0,
      bankAccountId: 'account-1',
      creditorName: 'Comunitat de prova',
      creditorIdentifier: 'ES37000A00000000',
      presenterName: null,
      presenterIdentifier: null,
      iban: 'ES4421000418499090909022',
    },
    'PUT',
  );
  expect(openFormModal()).toBeNull();
  expect(root.textContent).toContain('Configuració SEPA desada');
  expect(root.textContent).toContain('Versió 1');
});

it('keeps the stored IBAN on the same account and requires a new one when the account changes', async () => {
  const { post, button, click, fill, field } = await setup();
  await click('Modifica la configuració');
  expect(field<HTMLInputElement>('#sepa-settings-iban').value).toBe('');
  expect(field<HTMLInputElement>('#sepa-settings-iban').required).toBe(false);
  expect(openFormModal()!.textContent).toContain('•••• 9022');

  await fill('#sepa-settings-account', 'account-2');
  expect(field<HTMLInputElement>('#sepa-settings-iban').required).toBe(true);
  expect(button('Desa la configuració').disabled).toBe(true);

  await fill('#sepa-settings-account', 'account-1');
  await fill('#sepa-settings-name', 'Comunitat renovada');
  await click('Desa la configuració');
  expect(post).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/sepa-settings',
    expect.objectContaining({
      expectedVersion: 2,
      bankAccountId: 'account-1',
      creditorName: 'Comunitat renovada',
      iban: null,
    }),
    'PUT',
  );
});

it('discards a typed IBAN when the account changes and asks for it again', async () => {
  const { post, button, click, fill, field } = await setup();
  await click('Modifica la configuració');
  await fill('#sepa-settings-account', 'account-2');
  await fill('#sepa-settings-iban', 'ES1421000418409090909033');
  expect(button('Desa la configuració').disabled).toBe(false);

  await fill('#sepa-settings-account', 'account-1');
  await fill('#sepa-settings-account', 'account-2');
  expect(field<HTMLInputElement>('#sepa-settings-iban').value).toBe('');
  expect(field<HTMLInputElement>('#sepa-settings-iban').required).toBe(true);
  expect(button('Desa la configuració').disabled).toBe(true);
  expect(post).not.toHaveBeenCalled();
});

it('clears a typed IBAN when the editor is cancelled', async () => {
  const { post, click, fill, field } = await setup();
  await click('Modifica la configuració');
  await fill('#sepa-settings-iban', 'ES1421000418409090909033');
  await click('Cancel·la');
  expect(openFormModal()).toBeNull();
  await click('Modifica la configuració');
  expect(field<HTMLInputElement>('#sepa-settings-iban').value).toBe('');
  expect(post).not.toHaveBeenCalled();
});

it('keeps the editor open with the server reason when the save is rejected', async () => {
  const { post, click, fill } = await setup();
  post.mockRejectedValueOnce(
    new HttpErrorResponse({
      status: 400,
      error: { code: 'validation.failed', errors: { iban: ['sepa.iban.required'] } },
    }),
  );
  await click('Modifica la configuració');
  await fill('#sepa-settings-name', 'Comunitat renovada');
  await click('Desa la configuració');
  expect(openFormModal()).not.toBeNull();
  expect(openFormModal()!.querySelector('[role="status"]')!.textContent).toContain(
    'Indica l’IBAN del compte de cobrament',
  );
});

it('ignores a late profile from the previous community', async () => {
  const pending: { url: string; resolve: (value: SepaSettingsState) => void }[] = [];
  const { fixture, root, settle } = await setup(
    (url) => new Promise((resolve) => pending.push({ url, resolve })),
  );
  fixture.componentRef.setInput('communityId', 'community-b');
  await settle();
  expect(pending.map((item) => item.url.split('/')[3])).toEqual(['community-a', 'community-b']);
  pending[1].resolve({ ...saved, creditorName: 'Comunitat B' });
  await settle();
  pending[0].resolve({ ...saved, creditorName: 'Comunitat A' });
  await settle();
  expect(root.textContent).toContain('Comunitat B');
  expect(root.textContent).not.toContain('Comunitat A');
});
it('proposes the preferred bank account for a new profile and explains the empty presenter', async () => {
  const { click, field } = await setup(empty);
  await click('Configura el creditor');
  const select = field<HTMLSelectElement>('#sepa-settings-account');
  expect(select.value).toBe('account-2');
  expect(select.selectedOptions[0].textContent).toContain('★ compte preferit');
  expect(openFormModal()!.textContent).toContain(
    'Si no indiques presentador, el fitxer usarà les dades del creditor.',
  );
});
