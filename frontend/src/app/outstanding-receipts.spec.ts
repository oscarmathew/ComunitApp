import { TestBed } from '@angular/core/testing';
import { OutstandingReceipts } from './outstanding-receipts';
import { SessionService } from './session.service';

async function setup(count = 21) {
  const get = vi.fn(async () => ({
    page: 1,
    pageSize: 20,
    hasNext: true,
    count,
    total: '23456.78',
    asOf: '2026-12-14',
    items: [
      {
        id: 'a',
        property: 'b',
        propertyName: '1-1',
        kind: 'Ordinary',
        payerName: 'Test',
        dueDate: '2026-12-01',
        amount: '10.00',
        remaining: '3.55',
        returned: true,
        overdue: true,
      },
    ],
  }));
  const download = vi.fn(async () => {
    throw new Error('Offline');
  });
  TestBed.configureTestingModule({
    imports: [OutstandingReceipts],
    providers: [{ provide: SessionService, useValue: { get, download } }],
  });
  const fixture = TestBed.createComponent(OutstandingReceipts);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const button = () =>
    [...root.querySelectorAll('button')].find((b) => b.textContent.includes('Exporta CSV'))!;
  return { fixture, root, button, download, get };
}

it('uses the full filtered balance, exports the applied query only and handles failure', async () => {
  const { root, fixture, button, download, get } = await setup();
  expect(root.textContent).toContain('23.456,78 €');
  expect(root.textContent).toContain('3,55 €');
  const input = root.querySelector('input')!;
  input.value = ' A & B ';
  input.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  button().click();
  expect(download).not.toHaveBeenCalled();
  root.querySelector('form')!.dispatchEvent(new Event('submit'));
  await fixture.whenStable();
  expect(get).toHaveBeenLastCalledWith(
    '/api/communities/community-a/outstanding-receipts?page=1&search=A%20%26%20B',
  );
  button().click();
  await fixture.whenStable();
  expect(download).toHaveBeenCalledExactlyOnceWith(
    '/api/communities/community-a/outstanding-receipts/export?search=A%20%26%20B',
  );
  expect(root.querySelector('[role=alert]')?.textContent).toContain('CSV');
});

it('does not download partial reports', async () => {
  const { root, button, download } = await setup(5001);
  button().click();
  expect(download).not.toHaveBeenCalled();
  expect(root.textContent).toContain('5.000 rebuts');
});
