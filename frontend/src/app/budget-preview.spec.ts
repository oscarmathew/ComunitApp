import { openFormModal } from './shared/form-modal/form-modal.testing';
import { TestBed } from '@angular/core/testing';
import { BudgetPreview } from './budget-preview';
import { SessionService } from './session.service';

const entry = {
  start: '2027-07-01',
  end: '2028-06-30',
  version: 2,
  approved: true,
  reserveRate: '5.000000',
  meetingDate: '2027-06-10',
  effectiveFrom: '2027-07-01',
  agreement: 'Acta 1',
  reason: null,
};
async function setup(source = entry) {
  const post = vi.fn().mockResolvedValue(3);
  const get = vi.fn(async (path: string) => {
    if (path.endsWith('/budgets')) return [source];
    if (path.includes('/expense-report?'))
      return {
        categories: [
          { id: 'water', total: '120.45' },
          { id: 'energy', total: '11.01' },
        ],
      };
    if (path.includes('/expense-categories?'))
      return {
        items: [
          { id: 'water', name: 'Aigua' },
          { id: 'energy', name: 'Llum' },
        ],
        hasNext: false,
      };
    return { entry: source, lines: [{ id: 'water', name: 'Aigua', amount: '100.00' }] };
  });
  TestBed.configureTestingModule({
    imports: [BudgetPreview],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(BudgetPreview);
  fixture.componentRef.setInput('communityId', 'community');
  fixture.detectChanges();
  await fixture.whenStable();
  const element: HTMLElement = fixture.nativeElement;
  async function click(label: string) {
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect((openFormModal() ?? element).textContent).toContain(label);
    });
    const button = Array.from((openFormModal() ?? element).querySelectorAll('button')).find(
      (b) => b.textContent.trim() === label,
    );
    expect(button).toBeDefined();
    button!.click();
    await new Promise((resolve) => setTimeout(resolve, 0));
    fixture.detectChanges();
    await fixture.whenStable();
  }
  return { element, click, post, fixture, get };
}
describe('Annual budget workflow', () => {
  it('opens the assembly report and returns to the saved version without changes', async () => {
    const { element, click, post, fixture } = await setup();
    await click('Consulta');
    await click('Informe d’assemblea');
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(element.querySelector('.assembly-report')?.textContent).toContain('Acta 1');
    });
    await click('Torna al pressupost');
    expect(element.querySelector('.assembly-report')).toBeNull();
    expect(element.textContent).toContain('105,00 €');
    expect(post).not.toHaveBeenCalled();
  });

  it('opens the approved snapshot read-only and starts a separate draft revision', async () => {
    const { element, click, post } = await setup();
    await click('Consulta');
    expect((openFormModal() ?? element).textContent).toContain('105,00 €');
    expect((openFormModal() ?? element).querySelector('#water')).toBeNull();
    await click('Prepara una revisió');
    await click('Continua');
    expect((openFormModal() ?? element).querySelector<HTMLInputElement>('#water')?.value).toBe(
      '100.00',
    );
    await click('Continua');
    expect(post).not.toHaveBeenCalled();
    await click('Desa l’esborrany');
    expect(post).toHaveBeenCalledWith(
      '/api/communities/community/budgets/2027-07-01',
      {
        end: '2028-06-30',
        expectedVersion: 2,
        reserveRate: '5.000000',
        lines: [{ id: 'water', amount: '100.00' }],
      },
      'PUT',
    );
  });
  it('rejects empty exercises before saving and preserves edits after a version conflict', async () => {
    const { element, click, post } = await setup();
    await click('Nou exercici');
    await click('Continua');
    expect(post).not.toHaveBeenCalled();
    await click('Aigua');
    await click('Continua');
    const input = (openFormModal() ?? element).querySelector<HTMLInputElement>('#water')!;
    input.value = '10,24';
    input.dispatchEvent(new Event('input'));
    await click('Continua');
    post.mockRejectedValueOnce({ status: 409 });
    await click('Desa l’esborrany');
    expect((openFormModal() ?? element).querySelector('[role=alert]')?.textContent).toContain(
      'versió ha canviat',
    );
    await click('Enrere');
    expect(openFormModal()?.querySelector<HTMLInputElement>('#water')?.value).toBe('10,24');
  });

  it('distinguishes missing and zero amounts and keeps values across steps and removal', async () => {
    const { click, fixture, post } = await setup();
    await click('Nou exercici');
    await click('Afegeix-les totes');
    await click('Continua');
    const fill = (id: string, value: string) => {
      const field = openFormModal()!.querySelector<HTMLInputElement>('#' + id)!;
      field.value = value;
      field.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    fill('water', '0');
    await click('Continua');
    expect(openFormModal()?.textContent).toContain('Completa els imports');
    fill('energy', '100.005');
    await click('Continua');
    expect(openFormModal()?.textContent).toContain('màxim de dos decimals');
    fill('energy', '100,05');
    await click('Enrere');
    openFormModal()
      ?.querySelector<HTMLButtonElement>('[aria-label="Treu Llum del pressupost"]')!
      .click();
    await click('Llum');
    await click('Continua');
    expect(openFormModal()?.querySelector<HTMLInputElement>('#energy')?.value).toBe('100,05');
    await click('Continua');
    expect(openFormModal()?.textContent).toContain('100,05 €');
    expect(post).not.toHaveBeenCalled();
    await click('Desa l’esborrany');
    expect(post).toHaveBeenCalledWith(
      expect.any(String),
      expect.objectContaining({
        lines: [
          { id: 'water', amount: '0' },
          { id: 'energy', amount: '100.05' },
        ],
      }),
      'PUT',
    );
  });
});

it('separates the reserve and loads a category only on demand', async () => {
  const { fixture, element } = await setup();
  const api = TestBed.inject(SessionService);
  const get = vi.mocked(api.get);
  get.mockImplementation(async (path: string) => {
    if (path.includes('/budgets/'))
      return { entry, lines: [{ id: 'water', name: 'Aigua', amount: '100.00' }] };
    return {
      categories: [{ id: 'water', name: 'Aigua', total: '40.00', count: 1 }],
      rows: {
        items: [
          {
            id: 'e',
            categoryId: 'water',
            amount: '40.00',
            remaining: '20.00',
            date: entry.start,
            description: 'Factura 22',
          },
        ],
        page: 1,
        hasNext: false,
      },
    };
  });
  fixture.componentRef.setInput('section', 'tracking');
  fixture.detectChanges();
  await fixture.whenStable();
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).toContain('60,00 €');
  });
  expect(element.textContent).toContain('5,00 €');
  expect(element.textContent).not.toContain('Factura 22');
  Array.from(element.querySelectorAll<HTMLButtonElement>('button[aria-expanded=false]'))
    .find((button) => button.textContent.includes('Aigua'))!.click();
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(
    expect.stringContaining('&categoryId=water&pageSize=10&page=1'),
  );
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).toContain('Factura 22');
  });
  expect(element.textContent).toContain('20,00 €');
});

it('starts a new draft and only applies previous spending on explicit selection', async () => {
  const { click, post, get } = await setup({
    ...entry,
    start: '2022-07-01',
    end: '2023-06-30',
    effectiveFrom: '2022-07-01',
  });
  await click('Nou exercici');
  const field = (id: string) => openFormModal()!.querySelector<HTMLInputElement>('#' + id)!;
  expect(field('budget-start').value).toBe('2023-07-01');
  await click('Copia el pressupost anterior');
  expect(get).toHaveBeenCalledWith(
    '/api/communities/community/expense-report?from=2022-07-01&to=2023-06-30&pageSize=1',
  );
  await click('Inclou aquestes categories');
  await click('Continua');
  expect(field('energy').value).toBe('');
  expect(field('water').value).toBe('100.00');
  await click('Registrat · 120,45 €');
  expect(field('water').value).toBe('120.45');
  await click('Aprovat · 100,00 €');
  await click('Registrat · 11,01 €');
  await click('Continua');
  expect(post).not.toHaveBeenCalled();
  await click('Desa l’esborrany');
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community/budgets/2023-07-01',
    {
      expectedVersion: 0,
      end: '2024-06-30',
      reserveRate: '5.000000',
      lines: [
        { id: 'water', amount: '100.00' },
        { id: 'energy', amount: '11.01' },
      ],
    },
    'PUT',
  );
});

it('keeps the manual path available after a failed copy and never writes on cancel', async () => {
  const { click, post, get } = await setup();
  await click('Nou exercici');
  get.mockRejectedValueOnce(new Error());
  await click('Copia el pressupost anterior');
  expect(openFormModal()!.textContent).toContain('No s’ha pogut copiar');
  await click('Aigua');
  expect(openFormModal()!.textContent).not.toContain('Copia el pressupost anterior');
  await click('Continua');
  expect(openFormModal()!.querySelector<HTMLInputElement>('#water')!.value).toBe('');
  await click('Cancel·la');
  expect(post).not.toHaveBeenCalled();
});
