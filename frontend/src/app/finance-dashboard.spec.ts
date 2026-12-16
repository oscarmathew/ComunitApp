import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FinanceDashboard } from './finance-dashboard';
import { SessionService } from './session.service';

const snapshot = {
  today: '2026-12-13',
  spendingFrom: '2026-01-01',
  spending: [],
  accounts: [],
  budget: null,
  receipts: { amount: '12.30', count: 1 },
  expenses: { amount: '0', count: 0 },
  flows: [
    { month: '2026-11-01', incoming: '100', outgoing: '125.04', pending: 1 },
    { month: '2026-12-01', incoming: '50', outgoing: '0', pending: 0 },
  ],
};
function setup(get: ReturnType<typeof vi.fn>) {
  const route = (path: string) =>
    path.endsWith('/financial-indicators')
      ? Promise.reject(new HttpErrorResponse({ status: 404 }))
      : (get as unknown as (path: string) => Promise<unknown>)(path);
  TestBed.configureTestingModule({
    imports: [FinanceDashboard],
    providers: [{ provide: SessionService, useValue: { get: route } }],
  });
  const fixture = TestBed.createComponent(FinanceDashboard);
  fixture.componentRef.setInput('communityId', 'one');
  const root = fixture.nativeElement as HTMLElement;
  fixture.detectChanges();
  const wait = async (text: string) =>
    vi.waitFor(() => {
      fixture.detectChanges();
      expect(root.textContent).toContain(text);
    });
  return { root, fixture, wait };
}
it('selects a month, resets totals after a period change and opens outstanding receipts', async () => {
  const get = vi.fn().mockResolvedValue(snapshot);
  const { root, fixture, wait } = setup(get);
  await wait('24,96 €');
  expect(get).toHaveBeenCalledWith('/api/communities/one/finance-dashboard');
  const navigate = vi.fn();
  fixture.componentInstance.navigate.subscribe(navigate);
  root.querySelectorAll<HTMLButtonElement>('.month')[4].click();
  await wait('−25,04 €');
  root.querySelectorAll<HTMLButtonElement>('.range button')[2].click();
  await wait('24,96 €');
  expect(root.querySelectorAll('.month')).toHaveLength(12);
  root.querySelectorAll<HTMLButtonElement>('.month')[0].click();
  await wait('Sense moviments vàlids');
  root.querySelectorAll<HTMLButtonElement>('.metric')[1].click();
  expect(navigate).toHaveBeenCalledWith('outstanding');
  await wait('Encara no hi ha cap exercici');
  root.querySelector<HTMLButtonElement>('app-financial-indicators button[z-button]')!.click();
  expect(navigate).toHaveBeenCalledWith('budget');
});
it('does not present a failed request as an empty or zero balance', async () => {
  const get = vi.fn().mockRejectedValueOnce(new Error()).mockResolvedValue(snapshot);
  const { root, wait } = setup(get);
  await wait('Torna-ho a provar');
  expect(root.querySelector('.metric')).toBeNull();
  root.querySelector('button')!.click();
  await wait('Sense comptes');
  expect(root.textContent).toContain('Sense pressupost vigent');
});
