import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  output,
  signal,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideRefreshCw } from '@ng-icons/lucide';
import { SessionService } from './session.service';
import { PageWindow } from './shared/table-view';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { UI_IMPORTS } from './shared/ui-imports';

interface TreasuryAccount {
  id: string;
  name: string;
  balance: string | null;
  closingDate: string | null;
  revision: number;
  importedAt: string | null;
  lastMovement: string | null;
  collected: string;
  otherIncome?: string;
  paid: string;
  returned: string;
  net: string;
  pending: number;
  errors: number;
}

@Component({
  selector: 'app-treasury',
  imports: [ReactiveFormsModule, CivilDatePipe, NgIcon, ...UI_IMPORTS],
  providers: [provideIcons({ lucideRefreshCw })],
  templateUrl: './treasury.html',
})
export class Treasury {
  readonly communityId = input.required<string>();
  readonly timeZone = input.required<string>();
  readonly accounts = output<void>();
  readonly statements = output<void>();
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly data = signal<PageWindow<TreasuryAccount> | null>(null);
  protected readonly failed = signal(false);
  protected readonly selected = signal<TreasuryAccount | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly form = new FormGroup({
    date: new FormControl('', { nonNullable: true, validators: Validators.required }),
    amount: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^-?[0-9]{1,26}([.,][0-9]{1,2})?$/)],
    }),
  });
  protected readonly title = $localize`Confirma el saldo de tancament`;
  protected today() {
    return new Intl.DateTimeFormat('sv-SE', { timeZone: this.clock().zone }).format(new Date());
  }
  protected edit(account: TreasuryAccount) {
    this.error.set('');
    this.form.reset({
      date: account.closingDate ?? '',
      amount: account.balance?.replace('.', ',') ?? '',
    });
    this.selected.set(account);
  }
  protected async confirm() {
    const account = this.selected();
    if (!account || this.saving() || this.form.invalid) return;
    const { date, amount } = this.form.getRawValue();
    if (date > this.today() || (account.closingDate && date < account.closingDate)) {
      this.error.set($localize`Revisa la data de tancament.`);
      return;
    }
    const community = this.communityId();
    this.saving.set(true);
    this.error.set('');
    try {
      await this.session.post(
        '/api/communities/' + community + '/treasury/' + account.id + '/closings',
        {
          date,
          amount: amount.replace(',', '.'),
          expectedRevision: account.revision,
        },
      );
      if (community === this.communityId()) {
        this.selected.set(null);
        await this.load(this.data()?.page ?? 1);
      }
    } catch (error) {
      this.error.set(
        apiErrorMessage(
          error,
          $localize`No s’ha pogut confirmar el saldo. Revisa la data i l’import.`,
        ),
      );
    } finally {
      this.saving.set(false);
    }
  }
  private request = 0;
  constructor() {
    effect(() => {
      this.selected.set(null);
      void this.load(1, this.communityId());
    });
  }
  protected async load(page: number, community = this.communityId()) {
    const request = ++this.request;
    this.failed.set(false);
    this.data.set(null);
    try {
      const result = await this.session.get<PageWindow<TreasuryAccount>>(
        '/api/communities/' + community + '/treasury?page=' + page,
      );
      if (request === this.request && community === this.communityId()) this.data.set(result);
    } catch {
      if (request === this.request) this.failed.set(true);
    }
  }
  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
  protected euros(value: string) {
    const [whole, fraction = ''] = value.split('.');
    const sign = whole.startsWith('-') ? '−' : '';
    return (
      sign +
      BigInt(whole.replace('-', '')).toLocaleString(this.locale) +
      ',' +
      fraction.padEnd(2, '0') +
      ' €'
    );
  }
}
