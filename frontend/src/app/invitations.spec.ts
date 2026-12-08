import { TestBed } from '@angular/core/testing';
import { Invitations } from './invitations';
import { SessionService } from './session.service';
it('accepts a private invitation and never creates an unlinked community user from an email form', async () => {
  const post = vi.fn().mockResolvedValue(undefined);
  TestBed.configureTestingModule({ providers: [{ provide: SessionService, useValue: { post } }] });
  const fixture = TestBed.createComponent(Invitations);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const token = root.querySelector<HTMLInputElement>('#invitation-token')!;
  token.value = 'A'.repeat(64);
  token.dispatchEvent(new Event('input'));
  const password = root.querySelector<HTMLInputElement>('#new-password')!;
  password.value = 'Valid-test!123';
  password.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  root.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
  await fixture.whenStable();
  expect(post).toHaveBeenCalledExactlyOnceWith('/api/invitations/accept', {
    token: 'A'.repeat(64),
    password: 'Valid-test!123',
  });
  expect(root.querySelector('#invite-email')).toBeNull();
  expect(root.textContent).toContain('Invitació acceptada');
});
it('does not ask an existing signed-in account to choose a new password', async () => {
  TestBed.configureTestingModule({
    providers: [{ provide: SessionService, useValue: { post: vi.fn() } }],
  });
  const fixture = TestBed.createComponent(Invitations);
  fixture.componentRef.setInput('signedIn', true);
  await fixture.whenStable();
  expect(fixture.nativeElement.querySelector('#new-password')).toBeNull();
});
