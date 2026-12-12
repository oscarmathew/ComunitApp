import { TestBed } from '@angular/core/testing';
import { PreferredContacts } from './preferred-contacts';
import { SessionService } from './session.service';

describe('PreferredContacts', () => {
  async function setup(get: ReturnType<typeof vi.fn>) {
    TestBed.configureTestingModule({
      imports: [PreferredContacts],
      providers: [{ provide: SessionService, useValue: { get } }],
    });
    const fixture = TestBed.createComponent(PreferredContacts);
    fixture.componentRef.setInput('communityId', 'com1');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('requests and shows preferred contacts', async () => {
    const get = vi.fn().mockResolvedValue([
      { id: 'a', name: 'Joan', trade: 'Lampista', phone: '600000000', email: null, notes: null, version: 1, isPreferred: true },
    ]);
    const root = await setup(get);
    expect(get.mock.calls[0][0]).toContain('preferredOnly=true');
    expect(root.textContent).toContain('Joan');
    expect(root.querySelector('a[href="tel:600000000"]')).not.toBeNull();
  });

  it('renders nothing when there are no preferred contacts', async () => {
    const root = await setup(vi.fn().mockResolvedValue([]));
    expect(root.querySelector('z-card')).toBeNull();
  });

  it('shows an error when loading fails', async () => {
    const root = await setup(vi.fn().mockRejectedValue(new Error('x')));
    expect(root.textContent).toContain("No s'han pogut carregar");
  });
});
