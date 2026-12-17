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
});
