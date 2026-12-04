import { TestBed } from '@angular/core/testing';
import { Invitations } from './invitations';
import { SessionService } from './session.service';

it('submits the invitation form and displays the returned code', async () => {
  const post = vi.fn().mockResolvedValue({ token: 'test-invitation-code' });
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { post } }],
  });
  const fixture = TestBed.createComponent(Invitations);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const input = root.querySelector<HTMLInputElement>('#invite-email')!;
  input.value = 'person@example.test';
  input.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  root.querySelector<HTMLButtonElement>('button')!.click();
  await fixture.whenStable();
  expect(post).toHaveBeenCalledWith('/api/communities/community-a/invitations', {
    email: 'person@example.test',
  });
  expect(root.querySelector('textarea')?.value).toBe('test-invitation-code');
});
