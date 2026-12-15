import { TestBed } from '@angular/core/testing';
import { SessionService } from './session.service';
import { SetupBankAccounts } from './setup-bank-accounts';

describe('SetupBankAccounts', () => {
  it('creates an EUR account, emits changed and reloads the list', async () => {
    let accounts = [{ id: 'a1', name: 'Compte principal', currency: 'EUR' }];
    const get = vi.fn(async () => ({ items: accounts, hasNext: false }));
    const post = vi.fn(async (_path: string, body: { name: string }) => {
      accounts = [...accounts, { id: 'a2', name: body.name, currency: 'EUR' }];
      return {};
    });
    TestBed.configureTestingModule({
      imports: [SetupBankAccounts],
      providers: [{ provide: SessionService, useValue: { get, post } }],
    });
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(SetupBankAccounts);
    fixture.componentRef.setInput('communityId', 'c1');
    const changed = vi.fn();
    fixture.componentInstance.changed.subscribe(changed);
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    expect(get).toHaveBeenCalledWith(
      '/api/communities/c1/bank-accounts?page=1&pageSize=50&search=&sortBy=name&descending=false',
    );
    expect(root.textContent).toContain('Compte principal');

    const input = root.querySelector<HTMLInputElement>('#setup-bank-account-name')!;
    input.value = '  Compte reserva ';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(post).toHaveBeenCalledWith('/api/communities/c1/bank-accounts', {
      name: 'Compte reserva',
      currency: 'EUR',
      requestId: expect.any(String),
    });
    expect(changed).toHaveBeenCalledTimes(1);
    expect(get).toHaveBeenCalledTimes(2);
    expect(root.textContent).toContain('Compte reserva');
    expect(input.value).toBe('');
  });

  it('shows the server error when the account cannot be created', async () => {
    const get = vi.fn(async () => ({ items: [], hasNext: false }));
    const post = vi.fn(async () => {
      throw new Error('conflict');
    });
    TestBed.configureTestingModule({
      imports: [SetupBankAccounts],
      providers: [{ provide: SessionService, useValue: { get, post } }],
    });
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(SetupBankAccounts);
    fixture.componentRef.setInput('communityId', 'c1');
    await fixture.whenStable();
    const root: HTMLElement = fixture.nativeElement;
    expect(root.textContent).toContain('Encara no hi ha cap compte bancari.');
    const input = root.querySelector<HTMLInputElement>('#setup-bank-account-name')!;
    input.value = 'Compte';
    input.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    expect(root.textContent).toContain("No s'ha pogut crear el compte.");
  });
});
