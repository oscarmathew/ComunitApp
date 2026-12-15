import { TestBed } from '@angular/core/testing';
import { StatementImportProfiles } from './statement-import-profiles';
import { StatementMapping } from './statement-mapping';
import { SessionService } from './session.service';
const mapping: StatementMapping = {
  delimiter: ';',
  dateFormat: 'dd/MM/yyyy',
  decimalSeparator: ',',
  dateColumn: 0,
  descriptionColumn: 1,
  amountColumn: 2,
  debitColumn: null,
  creditColumn: null,
  referenceColumn: null,
  valueDateColumn: null,
  currencyColumn: null,
  outflowsAreNegative: true,
  hasHeader: true,
};
const profile = { id: 'profile-a', name: 'Monthly', mapping, currency: 'EUR', formatVersion: 1 };
async function setup() {
  const get = vi.fn(async (url: string): Promise<unknown> =>
    url.includes('?')
      ? { items: [{ id: profile.id, name: profile.name }], hasNext: true }
      : profile,
  );
  const post = vi.fn(async (_url: string, _body: unknown): Promise<unknown> => profile);
  TestBed.configureTestingModule({
    imports: [StatementImportProfiles],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(StatementImportProfiles);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('accountId', 'account-a');
  fixture.componentRef.setInput('mapping', mapping);
  const applied = vi.fn();
  fixture.componentInstance.applied.subscribe(applied);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const fill = async (id: string, value: string) => {
    const input = root.querySelector<HTMLInputElement | HTMLSelectElement>(id)!;
    input.value = value;
    input.dispatchEvent(new Event(input.tagName === 'SELECT' ? 'change' : 'input'));
    await fixture.whenStable();
  };
  const click = async (name: string) => {
    [...root.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === name)!
      .click();
    await fixture.whenStable();
  };
  return { fixture, root, get, post, applied, fill, click };
}
it('only applies a selected compatible profile explicitly and never writes an import or expense', async () => {
  const { get, post, applied, fill, click } = await setup();
  await fill('#statement-profile', 'profile-a');
  expect(applied).not.toHaveBeenCalled();
  expect(post).not.toHaveBeenCalled();
  await click('Aplica el perfil');
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/bank-accounts/account-a/statement-profiles/profile-a',
  );
  expect(applied).toHaveBeenCalledExactlyOnceWith(mapping);
  applied.mockClear();
  get.mockResolvedValueOnce({ ...profile, currency: 'USD' });
  await click('Aplica el perfil');
  expect(applied).not.toHaveBeenCalled();
  expect(post).not.toHaveBeenCalled();
});
it('reuses an idempotency key after a network failure and uses a new key for a changed configuration', async () => {
  const { fixture, root, post, fill, click } = await setup();
  await fill('#statement-profile-name', ' Monthly ');
  post.mockRejectedValueOnce(new Error('Offline'));
  await click('Desa el perfil');
  const first = post.mock.calls[0][1] as { requestId: string };
  await click('Desa el perfil');
  expect(post.mock.calls[1][1]).toEqual(
    expect.objectContaining({ requestId: first.requestId, name: 'Monthly', mapping }),
  );
  fixture.componentRef.setInput('mapping', { ...mapping, hasHeader: false });
  await fixture.whenStable();
  await click('Desa el perfil');
  expect((post.mock.calls[2][1] as { requestId: string }).requestId).not.toBe(first.requestId);
  fixture.componentRef.setInput('mapping', { ...mapping, referenceColumn: 0 });
  await fixture.whenStable();
  expect(
    [...root.querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent?.trim() === 'Desa el perfil',
    )!.disabled,
  ).toBe(true);
});
it('ignores a previous account response and clears names and selections on a context change', async () => {
  const { fixture, root, get, applied, fill, click } = await setup();
  await fill('#statement-profile', 'profile-a');
  await fill('#statement-profile-name', 'Private name');
  let resolve!: (value: unknown) => void;
  get.mockImplementationOnce(
    () =>
      new Promise((r) => {
        resolve = r;
      }),
  );
  await click('Aplica el perfil');
  fixture.componentRef.setInput('accountId', 'account-b');
  await fixture.whenStable();
  resolve(profile);
  await fixture.whenStable();
  expect(applied).not.toHaveBeenCalled();
  expect(root.querySelector<HTMLInputElement>('#statement-profile-name')!.value).toBe('');
  expect(root.querySelector<HTMLSelectElement>('#statement-profile')!.value).toBe('');
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('/account-b/statement-profiles?'));
});
it('does not replace manual changes made while a profile is loading and resets selection when paging', async () => {
  const { fixture, root, get, applied, fill, click } = await setup();
  await fill('#statement-profile', 'profile-a');
  let resolve!: (value: unknown) => void;
  get.mockImplementationOnce(
    () =>
      new Promise((r) => {
        resolve = r;
      }),
  );
  await click('Aplica el perfil');
  fixture.componentRef.setInput('mapping', { ...mapping, hasHeader: false });
  await fixture.whenStable();
  resolve(profile);
  await fixture.whenStable();
  expect(applied).not.toHaveBeenCalled();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(root.textContent).toContain('Has canviat les columnes');
  });
  await click('Perfils següents');
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('page=2&'));
  expect(root.querySelector<HTMLSelectElement>('#statement-profile')!.value).toBe('');
});

it('restores skipped title rows from v2 and rejects an invalid count', async () => {
  const { get, applied, fill, click } = await setup();
  await fill('#statement-profile', 'profile-a');
  for (const skipRows of [3, 1001]) {
    get.mockResolvedValueOnce({ ...profile, formatVersion: 2, mapping: { ...mapping, skipRows } });
    await click('Aplica el perfil');
  }
  expect(applied).toHaveBeenCalledExactlyOnceWith({ ...mapping, skipRows: 3 });
});
