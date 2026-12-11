import { TestBed } from '@angular/core/testing';
import { provideLocationMocks } from '@angular/common/testing';
import { PasswordRecovery } from './password-recovery';
import { SessionService } from './session.service';

async function render(post: ReturnType<typeof vi.fn>) {
  TestBed.configureTestingModule({
    providers: [provideLocationMocks(), { provide: SessionService, useValue: { post } }],
  });
  const fixture = TestBed.createComponent(PasswordRecovery);
  await fixture.whenStable();
  return fixture;
}
async function submit(fixture: Awaited<ReturnType<typeof render>>, selector: string, value: string) {
  const root = fixture.nativeElement as HTMLElement;
  const input = root.querySelector<HTMLInputElement>(selector)!;
  input.value = value;
  input.dispatchEvent(new Event('input'));
  await fixture.whenStable();
  root.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
  await fixture.whenStable();
  return root;
}

afterEach(() => window.history.replaceState(null, '', '/'));

it('requests a reset link without revealing whether the account exists', async () => {
  const post = vi.fn().mockResolvedValue(undefined);
  const fixture = await render(post);
  expect(fixture.nativeElement.querySelector('#reset-password')).toBeNull();
  const root = await submit(fixture, '#recovery-email', 'person@example.test');
  expect(post).toHaveBeenCalledExactlyOnceWith('/api/session/password-reset/request', {
    email: 'person@example.test',
  });
  expect(root.textContent).toContain('correspon a un compte');
});

it('resets the password with the token from the emailed link', async () => {
  window.history.replaceState(null, '', '/?password-reset=abc_-123&email=person%40example.test');
  const post = vi.fn().mockResolvedValue(undefined);
  const fixture = await render(post);
  expect(fixture.nativeElement.querySelector('#reset-email').value).toBe('person@example.test');
  const root = await submit(fixture, '#reset-password', 'Valid-test!123');
  expect(post).toHaveBeenCalledExactlyOnceWith('/api/session/password-reset/confirm', {
    email: 'person@example.test',
    password: 'Valid-test!123',
    token: 'abc_-123',
  });
  expect(root.textContent).toContain('Contrasenya restablerta');
});

it('explains a failed reset', async () => {
  window.history.replaceState(null, '', '/?password-reset=expired&email=person%40example.test');
  const fixture = await render(vi.fn().mockRejectedValue(new Error('400')));
  const root = await submit(fixture, '#reset-password', 'Valid-test!123');
  expect(root.textContent).toContain('pogut restablir');
});
