import { TestBed } from '@angular/core/testing';
import { Contacts } from './contacts';
import { SessionService } from './session.service';

describe('Contacts', () => {
  const rows = [
    { id: 'c1', name: 'Joan', trade: 'Lampista', phone: '600000000', email: null, notes: null, version: 1 },
  ];

  async function setup(canEdit = true) {
    const get = vi.fn().mockResolvedValue(rows);
    const post = vi.fn().mockResolvedValue({});
    TestBed.configureTestingModule({
      imports: [Contacts],
      providers: [{ provide: SessionService, useValue: { get, post } }],
    });
    const fixture = TestBed.createComponent(Contacts);
    fixture.componentRef.setInput('communityId', 'com1');
    fixture.componentRef.setInput('canEdit', canEdit);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, get, post, root: fixture.nativeElement as HTMLElement };
  }

  it('lists contacts of the community', async () => {
    const { root, get } = await setup();
    expect(get.mock.calls[0][0]).toContain('/api/communities/com1/contacts?');
    expect(root.textContent).toContain('Joan');
    expect(root.textContent).toContain('Lampista');
    expect(root.querySelector('a[href="tel:600000000"]')).not.toBeNull();
  });

  it('hides edit actions for read-only members', async () => {
    const { root } = await setup(false);
    expect(Array.from(root.querySelectorAll('button')).some((b) => b.textContent?.includes('Edita'))).toBe(false);
  });

  it('marks a contact as preferred', async () => {
    const { fixture, root, post } = await setup();
    const star = root.querySelector<HTMLButtonElement>('button[aria-label="Marca preferit"]')!;
    expect(star.getAttribute('aria-pressed')).toBe('false');
    star.click();
    await fixture.whenStable();
    expect(post).toHaveBeenCalledWith('/api/communities/com1/contacts/c1/preferred', { preferred: true, version: 1 });
  });

  it('creates a contact', async () => {
    const { fixture, root, post } = await setup();
    Array.from(root.querySelectorAll('button')).find((b) => b.textContent?.includes('Afegeix'))!.click();
    fixture.detectChanges();
    const type = (id: string, value: string) => {
      const input = root.querySelector<HTMLInputElement>(id)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    type('#contact-name', 'Ascensors SL');
    type('#contact-trade', 'Ascensors');
    root.querySelector<HTMLInputElement>('#contact-name')!.closest('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    expect(post).toHaveBeenCalledWith(
      '/api/communities/com1/contacts',
      expect.objectContaining({ name: 'Ascensors SL', trade: 'Ascensors', version: 1 }),
    );
  });
});
