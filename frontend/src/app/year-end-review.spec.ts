import { TestBed } from '@angular/core/testing';
import { attachmentName, SessionService } from './session.service';
import { YearEndReview } from './year-end-review';

const result = {
  start: '2025-04-01',
  end: '2026-03-31',
  today: '2026-05-01',
  latestVersion: 2,
  approvedVersion: 2,
  totals: { expenses: '10.00', payable: '1.00', issued: '20.00', receivable: '2.00' },
  canClose: false,
  closure: null,
  fingerprint: 'abc',
  accounts: [
    {
      id: 'a',
      name: 'Compte',
      confirmedBalance: '0.00',
      movements: 2,
      pending: 1,
      errors: 0,
      undatedErrors: 1,
    },
  ],
};

async function setup(
  get: ReturnType<typeof vi.fn>,
  post = vi.fn(),
  downloadNamed = vi.fn(async () => ({ file: new Blob(['zip']), name: null as string | null })),
) {
  await TestBed.configureTestingModule({
    imports: [YearEndReview],
    providers: [{ provide: SessionService, useValue: { get, post, downloadNamed } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(YearEndReview);
  fixture.componentRef.setInput('communityId', 'a');
  fixture.componentRef.setInput('start', result.start);
  fixture.detectChanges();
  return fixture;
}

it('keeps the selected period when earlier results arrive late', async () => {
  let finish!: (value: typeof result) => void;
  const first = new Promise<typeof result>((resolve) => (finish = resolve));
  const get = vi
    .fn()
    .mockReturnValueOnce(first)
    .mockResolvedValueOnce({ ...result, start: '2026-04-01', end: '2027-03-31', accounts: [] });
  const fixture = await setup(get);
  fixture.componentRef.setInput('start', '2026-04-01');
  fixture.detectChanges();
  await Promise.resolve();
  finish(result);
  await fixture.whenStable();
  fixture.detectChanges();
  expect(get).toHaveBeenLastCalledWith('/api/communities/a/financial-years/2026-04-01/review');
  expect(fixture.nativeElement.textContent).toContain('no té comptes');
  expect(fixture.nativeElement.textContent).not.toContain('Files sense data');
});

it('allows retry and displays confirmed zero separately from missing evidence', async () => {
  const fixture = await setup(
    vi.fn().mockRejectedValueOnce(new Error()).mockResolvedValueOnce(result),
  );
  await fixture.whenStable();
  fixture.detectChanges();
  expect(fixture.nativeElement.querySelector('[role=alert]')).toBeTruthy();
  fixture.nativeElement.querySelector('button').click();
  await fixture.whenStable();
  fixture.detectChanges();
  expect(fixture.nativeElement.textContent).toContain('0,00 €');
  expect(fixture.nativeElement.textContent).toContain('Files sense data');
  expect(fixture.nativeElement.textContent).not.toContain('Sense confirmació');
});

it('requires confirmation and reuses the same request after a failed close', async () => {
  const ready = { ...result, canClose: true, accounts: [] };
  const post = vi
    .fn()
    .mockRejectedValueOnce(new Error())
    .mockResolvedValueOnce({
      ...ready,
      canClose: false,
      closure: { agreement: 'Acta 1', recordedAt: '2026-05-01T10:00:00Z' },
    });
  const fixture = await setup(vi.fn().mockResolvedValue(ready), post);
  await fixture.whenStable();
  const component = fixture.componentInstance;
  component['confirming'].set(true);
  fixture.detectChanges();
  expect(fixture.nativeElement.querySelector('button[type=submit]').disabled).toBe(true);
  component['form'].patchValue({ agreement: 'Acta 1' });
  await component['close']();
  expect(post).not.toHaveBeenCalled();
  component['form'].patchValue({ coverage: true });
  await component['close']();
  expect(component['saveError']()).toBe(true);
  await component['close']();
  expect(post.mock.calls[0]).toEqual(post.mock.calls[1]);
  expect(post).toHaveBeenCalledWith('/api/communities/a/financial-years/2025-04-01/close', {
    agreement: 'Acta 1',
    coverageConfirmed: true,
    requestId: expect.any(String),
    fingerprint: 'abc',
  });
  fixture.detectChanges();
  expect(fixture.nativeElement.textContent).toContain('Exercici tancat');
  expect(fixture.nativeElement.textContent).not.toContain('Tanca l’exercici');
});

it('does not offer closing when reconciliation is incomplete', async () => {
  const post = vi.fn();
  const fixture = await setup(vi.fn().mockResolvedValue(result), post);
  await fixture.whenStable();
  fixture.detectChanges();
  expect(fixture.nativeElement.textContent).toContain('Resol els moviments');
  expect(fixture.nativeElement.textContent).not.toContain('Tanca l’exercici');
  expect(post).not.toHaveBeenCalled();
});

it('labels an open year export as provisional and reports a failed download', async () => {
  const download = vi
    .fn()
    .mockRejectedValueOnce(new Error())
    .mockResolvedValue({ file: new Blob(['zip']), name: null });
  const fixture = await setup(vi.fn().mockResolvedValue(result), vi.fn(), download);
  await fixture.whenStable();
  fixture.detectChanges();
  const root: HTMLElement = fixture.nativeElement;
  const exportButton = () =>
    [...root.querySelectorAll('button')].find((b) => b.textContent!.includes('Exporta'))!;
  expect(exportButton().textContent).toContain('Exporta (provisional)');
  expect(root.textContent).toContain('l’exportació és provisional');
  exportButton().click();
  await fixture.whenStable();
  fixture.detectChanges();
  expect(download).toHaveBeenCalledWith('/api/communities/a/financial-years/2025-04-01/export');
  expect(root.querySelector('[role=alert]')!.textContent).toContain('No s’ha pogut exportar');
  exportButton().click();
  await fixture.whenStable();
  fixture.detectChanges();
  expect(download).toHaveBeenCalledTimes(2);
  expect(root.querySelector('[role=alert]')).toBeNull();
});

it('exports a closed year without the provisional label', async () => {
  const closed = {
    ...result,
    closure: { agreement: 'Acta 1', recordedAt: '2026-05-01T10:00:00Z' },
  };
  const download = vi.fn(async () => ({ file: new Blob(['zip']), name: null }));
  const fixture = await setup(vi.fn().mockResolvedValue(closed), vi.fn(), download);
  await fixture.whenStable();
  fixture.detectChanges();
  const root: HTMLElement = fixture.nativeElement;
  expect(root.textContent).toContain('Exporta l’exercici');
  expect(root.textContent).not.toContain('provisional');
  const saved = savedNames();
  await fixture.componentInstance['download']();
  expect(download).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/a/financial-years/2025-04-01/export',
  );
  expect(saved).toEqual(['comunitapp-exercici-2025-04-01.zip']);
});

function savedNames() {
  const names: string[] = [];
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
    this: HTMLAnchorElement,
  ) {
    names.push(this.download);
  });
  return names;
}

it('saves the name chosen by the server when another session closed the year meanwhile', async () => {
  const download = vi.fn(async () => ({
    file: new Blob(['zip']),
    name: 'comunitapp-exercici-2025-04-01.zip',
  }));
  const fixture = await setup(vi.fn().mockResolvedValue(result), vi.fn(), download);
  await fixture.whenStable();
  fixture.detectChanges();
  expect(fixture.nativeElement.textContent).toContain('Exporta (provisional)');
  const saved = savedNames();
  await fixture.componentInstance['download']();
  expect(saved).toEqual(['comunitapp-exercici-2025-04-01.zip']);
});

it('falls back to the name from the screen when the server sends none', async () => {
  const fixture = await setup(vi.fn().mockResolvedValue(result));
  await fixture.whenStable();
  const saved = savedNames();
  await fixture.componentInstance['download']();
  expect(saved).toEqual(['comunitapp-exercici-2025-04-01-provisional.zip']);
});

it.each([
  [
    "attachment; filename=a.zip; filename*=UTF-8''comunitapp-exercici-2025-04-01.zip",
    'comunitapp-exercici-2025-04-01.zip',
  ],
  [
    'attachment; filename="comunitapp-exercici-2025-04-01-provisional.zip"',
    'comunitapp-exercici-2025-04-01-provisional.zip',
  ],
  ['attachment; filename=plain.zip', 'plain.zip'],
  ["attachment; filename*=UTF-8''..%2Fescape.zip", null],
  ['attachment; filename=".hidden"', null],
  ['attachment; filename="a b.zip"', null],
  ["attachment; filename*=UTF-8''%E0%A4%A", null],
  ['attachment', null],
  [null, null],
])('reads only a plain attachment name from %s', (header, expected) => {
  expect(attachmentName(header)).toBe(expected);
});
