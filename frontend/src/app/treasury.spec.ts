import { TestBed } from '@angular/core/testing';
import { SessionService } from './session.service';
import { Treasury } from './treasury';

const account = {
  id: 'first',
  revision: 0,
  balance: null,
  closingDate: null,
  name: 'Compte ordinari',
  importedAt: '2026-12-03T17:34:00Z',
  lastMovement: '2026-11-30',
  collected: '100.01',
  paid: '102',
  returned: '0',
  net: '-1.99',
  pending: 2,
  errors: 1,
};
function setup(get: ReturnType<typeof vi.fn>) {
  TestBed.configureTestingModule({
    imports: [Treasury],
    providers: [{ provide: SessionService, useValue: { get } }],
  });
  const fixture = TestBed.createComponent(Treasury);
  fixture.componentRef.setInput('communityId', 'one');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  fixture.detectChanges();
  const root = fixture.nativeElement as HTMLElement;
  async function wait(text: string) {
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(root.textContent).toContain(text);
    });
  }
  return { root, fixture, wait };
}

it('shows exact reconciled amounts and distinguishes import time from the transaction date', async () => {
  const get = vi.fn().mockResolvedValue({
    items: [account, { id: 'two', name: 'Reserva', importedAt: null }],
    page: 1,
    hasNext: false,
  });
  const { root, wait } = setup(get);
  await wait('Compte ordinari');
  expect(get).toHaveBeenCalledWith('/api/communities/one/treasury?page=1');
  expect(root.textContent).toContain('−1,99 €');
  expect(root.textContent).toContain('102,00 €');
  expect(root.textContent).toContain('18:34');
  expect(root.textContent).toContain('Encara no s’ha importat');
  expect(root.textContent).toContain('Files amb errors: 1');
});

it('ignores a late response from a previous community', async () => {
  let resolve!: (data: unknown) => void;
  const get = vi
    .fn()
    .mockReturnValueOnce(new Promise((done) => (resolve = done)))
    .mockResolvedValue({ items: [], page: 1, hasNext: false });
  const { root, fixture, wait } = setup(get);
  fixture.componentRef.setInput('communityId', 'two');
  await wait('Encara no hi ha cap compte');
  resolve({ items: [account], page: 1, hasNext: false });
  await fixture.whenStable();
  fixture.detectChanges();
  expect(root.textContent).not.toContain(account.name);
});

it('can retry after a failed request', async () => {
  const get = vi
    .fn()
    .mockRejectedValueOnce(new Error())
    .mockResolvedValue({ items: [account], page: 1, hasNext: false });
  const { root, wait } = setup(get);
  await wait('Torna-ho a provar');
  Array.from(root.querySelectorAll('button'))
    .find((b) => b.textContent.includes('Torna-ho'))!
    .click();
  await wait('Compte ordinari');
});

it('keeps a confirmed zero separate from later reconciliations', async () => {
  const get = vi
    .fn()
    .mockResolvedValue({
      items: [{ ...account, balance: '0.00', closingDate: '2026-11-29', revision: 2 }],
      page: 1,
      hasNext: false,
    });
  const { root, wait } = setup(get);
  await wait('Saldo confirmat');
  expect(root.textContent).toContain('Net conciliat després');
  expect(root.textContent).toContain('0,00 €');
  expect(root.textContent).toContain('−1,99 €');
  expect(root.textContent).not.toContain('Saldo pendent');
});
