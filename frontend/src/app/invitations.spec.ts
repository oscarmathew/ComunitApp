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

it('discards an invitation issued for a community after the active community changes', async () => {
  let resolve!: (value: { token: string }) => void;
  const post = vi
    .fn()
    .mockReturnValue(new Promise<{ token: string }>((complete) => (resolve = complete)));
  TestBed.configureTestingModule({ providers: [{ provide: SessionService, useValue: { post } }] });
  const fixture = TestBed.createComponent(Invitations);
  fixture.componentRef.setInput('communityId', 'community-a');
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const email = root.querySelector<HTMLInputElement>('#invite-email')!;
  email.value = 'person@example.test';
  email.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  root.querySelector<HTMLButtonElement>('button')!.click();
  fixture.componentRef.setInput('communityId', 'community-b');
  fixture.detectChanges();
  resolve({ token: 'private-code-for-community-a' });
  await fixture.whenStable();
  expect(root.querySelector('textarea')).toBeNull();
  expect(email.value).toBe('');
});
