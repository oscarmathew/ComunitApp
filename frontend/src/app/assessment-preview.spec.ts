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

it('opens an approved agreement and renders its saved rule and installments without recalculating it', async () => {
  const summary = {
    id: 'agreement',
    reference: 'Acta 3',
    concept: 'Façana',
    amount: '12.34',
    meetingDate: '2027-01-02',
  };
  const snapshot = {
    allocation: {
      ruleName: 'Regla antiga',
      ruleVersion: 2,
      amount: '12.34',
      shares: [{ propertyId: 'p', propertyName: 'Local històric', amount: '12.34' }],
      excluded: [],
    },
    installments: [{ dueDate: '2027-03-01', amount: '12.34' }],
  };
  const post = vi.fn();
  const get = vi.fn(async (path: string) => {
    if (path.endsWith('/installments/1'))
      return [
        { propertyId: 'p', propertyName: 'Local històric', amount: '12.34', dueDate: '2027-03-01' },
      ];
    if (path.endsWith('/agreements/agreement'))
      return { summary, snapshot, installmentsGenerated: false };
    if (path.includes('/agreements?')) return { items: [summary], hasNext: false };
    return { items: [], hasNext: false };
  });
  TestBed.configureTestingModule({
    imports: [AssessmentPreviewComponent],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(AssessmentPreviewComponent);
  fixture.componentRef.setInput('communityId', 'community');
  fixture.detectChanges();
  const element: HTMLElement = fixture.nativeElement;
  async function click(text: string) {
    await vi.waitFor(() => {
      fixture.detectChanges();
      const button = [...element.querySelectorAll('button')].find(
        (item) => item.textContent.trim() === text,
      );
      expect(button).toBeDefined();
      button!.click();
    });
  }
  await click('Acords registrats');
  await click('Acta 3');
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.textContent).toContain('Local històric');
  });
  expect(element.textContent).toContain('Regla antiga');
  expect(element.querySelector('#assessment-total')).toBeNull();
  expect(post).not.toHaveBeenCalled();
  await click('Genera els venciments per finca');
  await vi.waitFor(() => {
    fixture.detectChanges();
    expect(element.querySelector('#individual-due')).not.toBeNull();
    expect(element.querySelectorAll('tbody tr')).toHaveLength(2);
  });
  expect(post).toHaveBeenCalledWith(
    '/api/communities/community/assessments/agreements/agreement/installments',
    {},
  );
  expect(get).toHaveBeenCalledWith(
    '/api/communities/community/assessments/agreements/agreement/installments/1',
  );
});
