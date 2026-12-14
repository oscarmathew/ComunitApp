import { TestBed } from '@angular/core/testing';
import { AccountSecurity } from './account-security';
import { SessionService } from './session.service';

it('explains how to activate two-factor authentication from a help button', async () => {
  const get = vi.fn().mockResolvedValue({ enabled: false, recoveryCodesLeft: 0, required: true });
  TestBed.configureTestingModule({
    imports: [AccountSecurity],
    providers: [{ provide: SessionService, useValue: { get, post: vi.fn() } }],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(AccountSecurity);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const help = root.querySelector<HTMLButtonElement>(
    'button[aria-label="Ajuda sobre la verificació en dos passos"]',
  )!;

  expect(help).not.toBeNull();
  expect(help.querySelector('ng-icon')).not.toBeNull();

  help.click();
  await fixture.whenStable();

  const text = document.body.textContent ?? '';
  expect(text).toContain('Google Authenticator');
  expect(text).toContain('Microsoft Authenticator');
});
