import { TestBed } from '@angular/core/testing';
import { AssessmentPreviewComponent } from './assessment-preview';
import { SessionService } from './session.service';

it('submits explicit installments in EUR and clears a previous preview when an amount changes', async () => {
  const post = vi.fn().mockResolvedValue({
    allocation: {
      amount: '10.01',
      shares: [{ propertyId: 'p', propertyName: 'Local 1', amount: '10.01' }],
      excluded: [],
    },
    installments: [{ dueDate: '2027-01-01', amount: '10.01' }],
  });
  const get = vi.fn().mockResolvedValue({ items: [{ id: 'rule', name: 'Aigua' }], hasNext: false });
  TestBed.configureTestingModule({
    imports: [AssessmentPreviewComponent],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(AssessmentPreviewComponent);
  fixture.componentRef.setInput('communityId', 'community');
  fixture.detectChanges();
  const element: HTMLElement = fixture.nativeElement;
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector('#assessment-total')).toBeTruthy();
  });
  function fill(id: string, value: string) {
    const input = element.querySelector<HTMLInputElement>('#' + id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }
  fill('assessment-total', '10,01');
  fill('due-0', '2027-01-01');
  fill('amount-0', '10,01');
  element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).toContain('Local 1');
  });
  expect(post).toHaveBeenCalledWith('/api/communities/community/assessments/preview', {
    ruleId: 'rule',
    amount: '10.01',
    installments: [{ dueDate: '2027-01-01', amount: '10.01' }],
  });
  fill('amount-0', '10');
  fixture.detectChanges();
  expect(element.textContent).not.toContain('Local 1');
});
