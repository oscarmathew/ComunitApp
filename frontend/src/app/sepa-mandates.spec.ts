import { TestBed } from '@angular/core/testing';
import { SepaMandates } from './sepa-mandates';
import { SessionService } from './session.service';

it('retries registration with the same request ID and refreshes the masked mandate after revocation', async () => {
  const mandate = {
    id: 'mandate',
    creditorIdentifier: 'ES37000A00000000',
    reference: 'TEST-1',
    signedOn: '2024-01-01',
    maskedIban: '•••• 9022',
    evidenceReference: 'Document fictici',
    revokedAt: null as string | null,
    revocationReason: null as string | null,
    holderName: 'Titular fictici' as string | null,
    holderVersion: 1,
  };
  let created = false;
  const get = vi.fn(async () => ({
    items: created ? [mandate] : [],
    page: 1,
    pageSize: 50,
    hasNext: false,
  }));
  const post = vi.fn(async (path: string, _body: object) => {
    if (path.endsWith('/revocations')) {
      mandate.revokedAt = '2024-01-02T10:00:00Z';
      mandate.revocationReason = 'Baixa';
    } else {
      if (!created) {
        created = true;
        throw new Error('Response lost');
      }
    }
    return mandate;
  });
  TestBed.configureTestingModule({
    imports: [SepaMandates],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(SepaMandates);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('personId', 'person-a');
  fixture.componentRef.setInput('personName', 'Persona fictícia');
  await fixture.whenStable();

  const component = fixture.componentInstance;
  component['registering'].set(true);
  component['registration'].setValue({
    creditorIdentifier: mandate.creditorIdentifier,
    reference: mandate.reference,
    signedOn: mandate.signedOn,
    iban: 'ES4421000418499090909022',
    holderName: 'Titular fictici',
    evidenceReference: mandate.evidenceReference,
  });
  await component['register']();
  await component['register']();
  await fixture.whenStable();

  const root = fixture.nativeElement as HTMLElement;
  const path = '/api/communities/community-a/sepa-mandates';
  expect(get).toHaveBeenLastCalledWith(path + '?personId=person-a&page=1&pageSize=50');
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post.mock.calls[0][1]).toMatchObject({
    personId: 'person-a',
    holderName: 'Titular fictici',
    requestId: expect.any(String),
  });
  expect(root.textContent).toContain('•••• 9022');
  expect(component['registration'].getRawValue().iban).toBe('');

  component['revoking'].set(mandate);
  component['revocation'].setValue({ reason: 'Baixa' });
  await component['revoke']();
  await fixture.whenStable();
  expect(post).toHaveBeenLastCalledWith(path + '/mandate/revocations', { reason: 'Baixa' });
  expect(root.textContent).toContain('Revocat');
  expect(root.textContent).toContain('Baixa');
});

it('forgets a typed IBAN when the form is cancelled or the person changes', async () => {
  const get = vi.fn(async () => ({ items: [], page: 1, pageSize: 50, hasNext: false }));
  TestBed.configureTestingModule({
    imports: [SepaMandates],
    providers: [{ provide: SessionService, useValue: { get, post: vi.fn() } }],
  });
  const fixture = TestBed.createComponent(SepaMandates);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('personId', 'person-a');
  fixture.componentRef.setInput('personName', 'Persona fictícia');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const click = async (label: string) => {
    [...root.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent!.includes(label))!
      .click();
    await fixture.whenStable();
  };
  const typeIban = async () => {
    await click('Afegeix un mandat');
    const iban = root.querySelector<HTMLInputElement>('#sepa-iban')!;
    expect(iban.value).toBe('');
    iban.value = 'ES4421000418499090909022';
    iban.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };

  await typeIban();
  await click('Cancel·la');
  expect(root.querySelector('#sepa-iban')).toBeNull();
  await typeIban();

  fixture.componentRef.setInput('personId', 'person-b');
  fixture.componentRef.setInput('personName', 'Una altra persona fictícia');
  await fixture.whenStable();
  expect(root.querySelector('#sepa-iban')).toBeNull();
  expect(fixture.componentInstance['registration'].getRawValue().iban).toBe('');
  await click('Afegeix un mandat');
  expect(root.querySelector<HTMLInputElement>('#sepa-iban')!.value).toBe('');
  expect(root.querySelector<HTMLInputElement>('#sepa-holder')!.value).toBe(
    'Una altra persona fictícia',
  );
});

it('changes the verified account holder with a reason and shows its history', async () => {
  const mandate = {
    id: 'mandate',
    creditorIdentifier: 'ES37000A00000000',
    reference: 'TEST-1',
    signedOn: '2024-01-01',
    maskedIban: '•••• 9022',
    evidenceReference: 'Document fictici',
    revokedAt: null,
    revocationReason: null,
    holderName: null as string | null,
    holderVersion: 0,
  };
  const history = [
    {
      version: 1,
      name: 'Cònjuge fictici',
      evidenceReference: 'Arxiu 2',
      reason: null,
      actorName: 'Administradora fictícia',
      recordedAt: '2024-01-03T10:00:00Z',
    },
  ];
  const get = vi.fn(async (path: string) =>
    path.endsWith('/holders')
      ? mandate.holderVersion
        ? history
        : []
      : { items: [mandate], page: 1, pageSize: 50, hasNext: false },
  );
  const post = vi.fn(async () => {
    mandate.holderName = 'Cònjuge fictici';
    mandate.holderVersion = 1;
    return mandate;
  });
  TestBed.configureTestingModule({
    imports: [SepaMandates],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(SepaMandates);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('personId', 'person-a');
  fixture.componentRef.setInput('personName', 'Persona fictícia');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const component = fixture.componentInstance;
  expect(root.textContent).toContain('Pendent de verificar');

  await component['openHolder'](mandate);
  await fixture.whenStable();
  expect(root.textContent).toContain('Titular pendent de verificar.');
  // A legacy mandate gets its first holder without a change reason, but only once verified.
  component['holder'].patchValue({ name: 'Cònjuge fictici', evidenceReference: 'Arxiu 2' });
  expect(component['holder'].invalid).toBe(true);
  component['holder'].patchValue({ verified: true });
  expect(component['holder'].valid).toBe(true);
  await component['changeHolder']();
  await fixture.whenStable();
  expect(post).toHaveBeenCalledWith('/api/communities/community-a/sepa-mandates/mandate/holders', {
    requestId: expect.any(String),
    version: 0,
    name: 'Cònjuge fictici',
    evidenceReference: 'Arxiu 2',
    reason: null,
    verified: true,
  });
  expect(root.textContent).toContain('Titular del mandat actualitzat.');
  expect(root.textContent).toContain('Cònjuge fictici');

  await component['openHolder'](mandate);
  await fixture.whenStable();
  expect(root.textContent).toContain('Administradora fictícia');
  component['holder'].patchValue({ name: 'Altre', evidenceReference: 'Arxiu 3', verified: true });
  expect(component['holder'].invalid).toBe(true);
});
