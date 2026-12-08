import { TestBed } from '@angular/core/testing';
import { PropertyDetail } from './property-details';
import { SessionService } from './session.service';
it('shows the coefficient as read-only, preserves zero and provides ownership context', async () => {
  const get = vi.fn(async (path: string) =>
    path.endsWith('/coefficient')
      ? { value: '0', model: 'Percentage', policyVersion: 1 }
      : {
          items: [
            {
              id: 'ownership-a',
              personName: 'Fictional owner',
              validFrom: '2026-01-01',
              validTo: null,
            },
          ],
          hasNext: true,
        },
  );
  const post = vi.fn();
  TestBed.configureTestingModule({
    imports: [PropertyDetail],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(PropertyDetail);
  for (const [key, value] of Object.entries({
    communityId: 'community-a',
    propertyId: 'property-a',
    propertyName: 'Home A',
    kind: 'Residential',
    canEdit: true,
  }))
    fixture.componentRef.setInput(key, value);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  await vi.waitFor(() => expect(root.textContent).toContain('Fictional owner'));
  expect(root.textContent).toContain('Hi ha més titularitats');
  expect(root.textContent).toMatch(/0\s*%/);
  expect(root.textContent).toContain('Configura');
  expect(root.querySelector('input, form, app-property-coefficient')).toBeNull();
  expect(post).not.toHaveBeenCalled();
  expect(get).toHaveBeenCalledTimes(2);
});

it('does not request privileged coefficient or ownership data without local administration', async () => {
  const get = vi.fn();
  TestBed.configureTestingModule({
    imports: [PropertyDetail],
    providers: [{ provide: SessionService, useValue: { get } }],
  });
  const fixture = TestBed.createComponent(PropertyDetail);
  for (const [key, value] of Object.entries({
    communityId: 'community-a',
    propertyId: 'property-a',
    propertyName: 'Home A',
    kind: 'Residential',
    canEdit: false,
  }))
    fixture.componentRef.setInput(key, value);
  await fixture.whenStable();
  expect(get).not.toHaveBeenCalled();
  expect(fixture.nativeElement.textContent).not.toContain('Gestiona titularitats');
  expect(fixture.nativeElement.querySelector('[role=status]')).toBeNull();
});
