import { SessionService } from './session.service';
import { TestBed } from '@angular/core/testing';
import { App } from './app';

describe('Community shell', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [{
        provide: SessionService,
        useValue: {
          get: async () => [],
          capabilities: async () => ({ canCreateCommunity: false }),
          communities: async () => [
            { id: 'demo-a', name: 'Comunitat de mostra A' },
            { id: 'demo-b', name: 'Comunitat de mostra B' },
          ],
          changeSession: async () => {},
        },
      }],
    });
  });
  const preferenceKey = 'comunitapp.ui.last-community';

  afterEach(() => localStorage.removeItem(preferenceKey));

  it('updates the displayed community when the selection changes', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    const select = root.querySelector('select')!;
    select.value = 'demo-b';
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();

    expect(root.querySelector('#selected')?.textContent).toContain('Comunitat de mostra B');
    expect(localStorage.getItem(preferenceKey)).toBe('demo-b');
  });

  it.each([
    ['demo-b', 'demo-b', 'Comunitat de mostra B'],
    ['unknown', 'demo-a', 'Comunitat de mostra A'],
  ])('restores a valid stored community and falls back for %s', async (saved, expected, name) => {
    localStorage.setItem(preferenceKey, saved);
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;

    expect(root.querySelector('select')?.value).toBe(expected);
    expect(root.querySelector('#selected')?.textContent).toContain(name);
  });

  it('opens the mobile menu and exposes its expanded state', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    const button = root.querySelector('button')!;
    button.click();
    await fixture.whenStable();

    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(root.querySelector('#sidebar')?.classList.contains('hidden')).toBe(false);
  });
});
