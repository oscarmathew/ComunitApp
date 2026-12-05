import { TestBed } from '@angular/core/testing';
import { CommunityForm } from './community-form';
import { SessionService } from './session.service';

it.each([false, true])(
  'saves a community with the appropriate HTTP method (editing=%s)',
  async (editing) => {
    const post = vi.fn().mockResolvedValue(editing ? null : { id: 'created' });
    TestBed.configureTestingModule({
      providers: [{ provide: SessionService, useValue: { post } }],
    });
    const fixture = TestBed.createComponent(CommunityForm);
    if (editing)
      fixture.componentRef.setInput('community', {
        id: 'existing',
        name: 'Existing',
        timeZoneId: 'Europe/Madrid',
        canInvite: true,
        version: 7,
      });
    const saved = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    const name = root.querySelector<HTMLInputElement>('input')!;
    name.value = 'Updated community';
    name.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    root.querySelector<HTMLButtonElement>('button')!.click();
    await fixture.whenStable();
    expect(post).toHaveBeenCalledWith(
      editing ? '/api/communities/existing' : '/api/communities',
      { name: 'Updated community', timeZoneId: 'Europe/Madrid', version: editing ? 7 : 1 },
      editing ? 'PUT' : 'POST',
    );
    expect(saved).toHaveBeenCalledWith(editing ? 'existing' : 'created');
  },
);
