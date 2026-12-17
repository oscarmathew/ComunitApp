import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FinancialIndicators, Indicators } from './financial-indicators';
import { SessionService } from './session.service';
import { openFormModal } from './shared/form-modal/form-modal.testing';

const account = {
  id: 'a',
  name: 'Compte corrent',
  movementsUntil: '2026-03-31',
  lastImportAt: '2026-04-02T08:30:00Z',
  movements: 5,
  pending: 2,
  errors: 1,
  undatedErrors: 1,
  openingBalance: '50.00',
  closingBalance: '185.00',
  netMovement: '135.00',
  difference: '0.00',
  duplicateGroups: 21,
  duplicates: [{ date: '2025-05-01', amount: '100.00', description: 'Quota', rows: 2 }],
};
const indicators: Indicators = {
  start: '2025-04-01',
  end: '2026-03-31',
  today: '2026-12-12',
  cutOff: '2026-03-31',
  closed: true,
  accounts: [
    account,
    {
      ...account,
      id: 'b',
      name: 'Reserva',
      difference: '-12.50',
      duplicateGroups: 0,
      duplicates: [],
    },
    {
      ...account,
      id: 'c',
      name: 'Nou',
      movementsUntil: null,
      lastImportAt: null,
      openingBalance: null,
      closingBalance: null,
      difference: null,
      netMovement: '0.00',
      duplicateGroups: 0,
      duplicates: [],
    },
  ],
};

function setup(get: ReturnType<typeof vi.fn>) {
  TestBed.configureTestingModule({
    imports: [FinancialIndicators],
    providers: [{ provide: SessionService, useValue: { get } }],
  });
  const fixture = TestBed.createComponent(FinancialIndicators);
  fixture.componentRef.setInput('communityId', 'one');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  const root = fixture.nativeElement as HTMLElement;
  fixture.detectChanges();
  const wait = async (text: string) =>
    vi.waitFor(() => {
      fixture.detectChanges();
      expect(root.textContent).toContain(text);
    });
  return { root, fixture, wait };
}

it('shows bank checks, pending work and possible duplicates per account', async () => {
  const get = vi.fn().mockResolvedValue(indicators);
  const { root, fixture, wait } = setup(get);
  await wait('Compte corrent');
  expect(get).toHaveBeenCalledWith('/api/communities/one/financial-indicators');
  const rows = root.querySelectorAll('tbody tr');
  expect(rows).toHaveLength(3);
  expect(rows[0].textContent).toContain('Quadra');
  expect(rows[0].textContent).toContain('+1 sense data');
  expect(rows[0].textContent).toContain('135,00 €');
  expect(rows[1].textContent).toContain('Diferència −12,50 €');
  expect(rows[2].textContent).toContain('No es pot comprovar');
  expect(rows[2].textContent).toContain('Sense moviments');
  expect(rows[2].textContent).toContain('Mai');
  expect(root.textContent).toContain('Tancat');
  expect(root.textContent).toContain('Quota');
  expect(root.textContent).toContain('Es mostren 1 de 21');
  expect(root.querySelector('[role="region"]')?.getAttribute('tabindex')).toBe('0');
  const navigate = vi.fn();
  fixture.componentInstance.navigate.subscribe(navigate);
  const links = root.querySelectorAll<HTMLButtonElement>('.link');
  links[0].click();
  links[1].click();
  expect(navigate.mock.calls).toEqual([['imports'], ['budget']]);
});

it('explains a missing year and retries failed requests without showing zeros', async () => {
  const get = vi
    .fn()
    .mockRejectedValueOnce(new HttpErrorResponse({ status: 404 }))
    .mockRejectedValueOnce(new HttpErrorResponse({ status: 500 }))
    .mockResolvedValue(indicators);
  const { root, fixture, wait } = setup(get);
  await wait('Encara no hi ha cap exercici');
  expect(root.querySelector('table')).toBeNull();
  (fixture.componentInstance as unknown as { load(): Promise<void> }).load();
  await wait('No s’han pogut carregar els indicadors.');
  expect(root.querySelector('table')).toBeNull();
  root.querySelector<HTMLButtonElement>('button[z-button]')!.click();
  await wait('Compte corrent');
});

it('lists the rows behind an indicator and opens the selected movement', async () => {
  const row = (id: string, description: string) => ({
    batch: 'batch-1',
    id,
    rowNumber: 3,
    date: id === 'undated' ? null : '2025-08-01',
    amount: id === 'undated' ? null : '-30.00',
    description,
    reference: 'L',
    errors: id === 'undated' ? ['statement.date.invalid'] : [],
  });
  const get = vi.fn((path: string) => {
    if (!path.includes('/rows?')) return Promise.resolve(indicators);
    const page = new URLSearchParams(path.split('?')[1]).get('page');
    return Promise.resolve(
      page === '1'
        ? {
            items: [row('r1', 'Llum'), row('undated', 'Sense data')],
            page: 1,
            pageSize: 25,
            hasNext: true,
          }
        : { items: [row('r2', 'Aigua')], page: 2, pageSize: 25, hasNext: false },
    );
  });
  const { root, fixture, wait } = setup(get);
  await wait('Compte corrent');
  const pending = root.querySelector<HTMLButtonElement>(
    'button[aria-label="Mostra els 2 moviments pendents de Compte corrent"]',
  )!;
  expect(pending.textContent?.trim()).toBe('2');
  pending.click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(openFormModal()?.textContent).toContain('Llum');
  });
  const query = new URLSearchParams(get.mock.calls.at(-1)![0].split('?')[1]);
  expect(Object.fromEntries(query)).toEqual({
    account: 'a',
    kind: 'pending',
    start: '2025-04-01',
    page: '1',
    pageSize: '25',
  });
  const modal = openFormModal()!;
  expect(modal.textContent).toContain('Moviments pendents');
  expect(modal.textContent).toContain('−30,00 €');
  expect(modal.textContent).toContain('Data no vàlida');
  const next = [...modal.querySelectorAll<HTMLButtonElement>('button')].find(
    (button) => button.textContent?.trim() === 'Següent',
  )!;
  next.click();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(openFormModal()?.textContent).toContain('Aigua');
  });
  const movement = vi.fn();
  fixture.componentInstance.movement.subscribe(movement);
  [...openFormModal()!.querySelectorAll<HTMLButtonElement>('button')]
    .find((button) => button.textContent?.includes('Obre el moviment'))!
    .click();
  expect(movement).toHaveBeenCalledWith({ batch: 'batch-1', row: 'r2' });
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(openFormModal()).toBeNull();
  });
});
