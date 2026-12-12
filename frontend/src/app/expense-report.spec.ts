import { TestBed } from '@angular/core/testing';
import { ExpenseReport } from './expense-report';
import { SessionService } from './session.service';
const response = {
  count: 2,
  total: '12.31',
  currency: 'EUR',
  communityName: 'Comunitat de prova',
  categories: [{ id: 'services', name: 'Serveis', count: 2, total: '12.31' }],
  rows: {
    page: 1,
    pageSize: 50,
    hasNext: true,
    items: [
      {
        id: 'expense-a',
        date: '2026-12-01',
        description: 'Aigua',
        categoryName: 'Serveis',
        amount: '12.30',
      },
    ],
  },
};
async function setup() {
  const get = vi.fn(async (_url: string): Promise<unknown> => response);
  const download = vi.fn(async (_url: string): Promise<Blob> => {
    throw new Error('Offline');
  });
  TestBed.configureTestingModule({
    imports: [ExpenseReport],
    providers: [{ provide: SessionService, useValue: { get, download } }],
  });
  const fixture = TestBed.createComponent(ExpenseReport);
  fixture.componentRef.setInput('communityId', 'community-a');
  const view = vi.fn();
  fixture.componentInstance.viewExpense.subscribe(view);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const fill = async (id: string, value: string) => {
    const e = root.querySelector<HTMLInputElement>(id)!;
    e.value = value;
    e.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  };
  const click = async (name: string) => {
    [...root.querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => (b.getAttribute('aria-label') ?? b.textContent?.trim()) === name)!
      .click();
    await fixture.whenStable();
  };
  return { fixture, root, get, download, view, fill, click };
}
it('keeps inclusive dates and totals for the full filtered set when paging and emits a read-only detail action', async () => {
  const { root, get, view, fill, click } = await setup();
  await fill('#report-from', '2026-12-01');
  await fill('#report-to', '2026-12-31');
  await fill('#report-search', 'Aigua');
  await click('Aplica els filtres');
  expect(get).toHaveBeenLastCalledWith(
    expect.stringContaining('from=2026-12-01&to=2026-12-31&search=Aigua'),
  );
  expect(root.textContent).toContain('12,31');
  await click('Següent');
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('page=2&'));
  expect(root.textContent).toContain('12,31');
  const assembly = root.querySelector('.assembly-report')!;
  expect(assembly.textContent).toContain('Comunitat de prova');
  expect(assembly.textContent).toContain('Del 01/12/2026 al 31/12/2026');
  expect(assembly.textContent).toContain('Serveis');
  const print = vi.spyOn(window, 'print').mockImplementation(() => undefined);
  try {
    await click('Imprimeix el resum per a l’assemblea');
    expect(print).toHaveBeenCalledOnce();
  } finally {
    print.mockRestore();
  }
  await click('Visualitza la despesa');
  expect(view).toHaveBeenCalledExactlyOnceWith('expense-a');
});
it('rejects a reversed date interval before requesting data and exports all applied results rather than just a page', async () => {
  const { root, get, download, fill, click } = await setup();
  await fill('#report-from', '2026-12-31');
  await fill('#report-to', '2026-12-01');
  await click('Aplica els filtres');
  expect(get).toHaveBeenCalledTimes(1);
  expect(root.textContent).toContain('La data final');
  await fill('#report-to', '2026-12-31');
  await click('Aplica els filtres');
  await click('Següent');
  await click('Descarrega el CSV');
  expect(download).toHaveBeenCalledExactlyOnceWith(
    expect.stringContaining('/community-a/expense-report/export?'),
  );
  const query = download.mock.calls[0][0];
  expect(query).toContain('from=2026-12-31');
  expect(query).not.toContain('page=');
  expect(root.textContent).toContain('5.000 despeses');
});
it('retains filters when inactive, discards stale responses and clears private filters when the community changes', async () => {
  const { fixture, root, get, fill, click } = await setup();
  await fill('#report-search', 'Private search');
  await click('Aplica els filtres');
  let resolve!: (value: unknown) => void;
  get.mockImplementationOnce(
    () =>
      new Promise((r) => {
        resolve = r;
      }),
  );
  await click('Actualitza la taula');
  fixture.componentRef.setInput('active', false);
  await fixture.whenStable();
  resolve({ ...response, total: '999.99' });
  await fixture.whenStable();
  fixture.componentRef.setInput('active', true);
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('search=Private+search'));
  fixture.componentRef.setInput('communityId', 'community-b');
  await fixture.whenStable();
  expect(root.querySelector<HTMLInputElement>('#report-search')!.value).toBe('');
  expect(root.textContent).not.toContain('999,99');
  expect(get).toHaveBeenLastCalledWith(expect.stringContaining('/community-b/expense-report?'));
});
it('renders exact aggregates larger than JavaScript numeric precision without numeric conversion', async () => {
  const { fixture, root, get, click } = await setup();
  get.mockResolvedValueOnce({ ...response, total: '99999999999999999999999999990.00' });
  await click('Actualitza la taula');
  await fixture.whenStable();
  expect(root.textContent).toContain('99999999999999999999999999990,00');
});
