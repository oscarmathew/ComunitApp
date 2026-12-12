import { provideLocationMocks } from '@angular/common/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { TestBed } from '@angular/core/testing';
import { routes } from './app.routes';
import { SessionService } from './session.service';
import { App } from './app';

it('asks for the second factor after a valid password and completes the sign-in', async () => {
  let signedIn = false;
  const post = vi.fn(async (path: string) => {
    if (path === '/api/session/login') return { twoFactorRequired: true };
    signedIn = true;
    return null;
  });
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      provideRouter(routes),
      provideLocationMocks(),
      {
        provide: SessionService,
        useValue: {
          post,
          get: async () => [],
          communities: async () => {
            if (!signedIn) throw new HttpErrorResponse({ status: 401 });
            return [];
          },
          capabilities: async () => ({ canCreateCommunity: false }),
        },
      },
    ],
  });
  await TestBed.compileComponents();
  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();
  const root: HTMLElement = fixture.nativeElement;
  const type = (selector: string, value: string) => {
    const field = root.querySelector<HTMLInputElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  };
  type('#email', 'admin@example.test');
  type('#password', 'Secret!123');
  root.querySelector('form')!.dispatchEvent(new Event('submit'));
  await fixture.whenStable();

  expect(root.querySelector('#two-factor-code')).not.toBeNull();
  type('#two-factor-code', '123456');
  await fixture.whenStable();
  root.querySelector('form')!.dispatchEvent(new Event('submit'));
  await fixture.whenStable();

  expect(post).toHaveBeenLastCalledWith('/api/session/two-factor', { code: '123456' });
  expect(root.querySelector('#two-factor-code')).toBeNull();
});
