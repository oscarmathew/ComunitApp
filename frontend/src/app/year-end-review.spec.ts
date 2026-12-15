import { TestBed } from '@angular/core/testing';
import { SessionService } from './session.service';
import { YearEndReview } from './year-end-review';

const result = {
  start: '2025-04-01',
  end: '2026-03-31',
  today: '2026-05-01',
  latestVersion: 2,
  approvedVersion: 2,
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

async function setup(get: ReturnType<typeof vi.fn>) {
  await TestBed.configureTestingModule({
    imports: [YearEndReview],
    providers: [{ provide: SessionService, useValue: { get } }],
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
  expect(fixture.nativeElement.textContent).not.toContain('0,00 €');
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
