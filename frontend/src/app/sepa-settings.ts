/// <reference types="@angular/localize" />
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  output,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { distinctUntilChanged } from 'rxjs';
import { apiErrorMessage } from './api-error';
import { SepaBankSchedule } from './sepa-bank-schedule';
import { SessionService } from './session.service';
import { communityClock } from './shared/community-clock';
import { UI_IMPORTS } from './shared/ui-imports';

export interface SepaSettingsState {
  version: number;
  bankAccountId: string | null;
  bankAccountName: string | null;
  creditorName: string | null;
  creditorIdentifier: string | null;
  presenterName: string | null;
  presenterIdentifier: string | null;
  maskedIban: string | null;
  updatedBy: string | null;
  updatedAt: string | null;
}
interface AccountOption {
  id: string;
  name: string;
  isPreferred?: boolean;
}

@Component({
  selector: 'app-sepa-settings',
  imports: [ReactiveFormsModule, SepaBankSchedule, ...UI_IMPORTS],
  templateUrl: './sepa-settings.html',
})
export class SepaSettings {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly state = signal<SepaSettingsState | null>(null);
  protected readonly accounts = signal<AccountOption[]>([]);
  protected readonly editing = signal(false);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly preferredLabel = $localize`compte preferit`;
  private request = 0;
  protected readonly form = new FormGroup({
    bankAccountId: new FormControl('', { nonNullable: true, validators: Validators.required }),
    creditorName: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(70)],
    }),
    creditorIdentifier: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.minLength(16), Validators.maxLength(16)],
    }),
    presenterName: new FormControl('', { nonNullable: true, validators: Validators.maxLength(70) }),
    presenterIdentifier: new FormControl('', {
      nonNullable: true,
      validators: [Validators.minLength(16), Validators.maxLength(16)],
    }),
    iban: new FormControl('', { nonNullable: true, validators: Validators.maxLength(32) }),
  });

  constructor() {
    // A typed IBAN belongs to the account selected when it was entered.
    this.form.controls.bankAccountId.valueChanges
      .pipe(distinctUntilChanged(), takeUntilDestroyed())
      .subscribe(() => this.form.controls.iban.setValue(''));
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        this.close();
        void this.load(community);
      });
    });
  }

  private path(community = this.communityId()) {
    return `/api/communities/${community}/sepa-settings`;
  }

  protected formatInstant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }

  // The stored IBAN can only be kept while the profile stays on the same account.
  protected get ibanRequired() {
    const state = this.state();
    return (
      !state ||
      state.version === 0 ||
      this.form.controls.bankAccountId.value !== state.bankAccountId
    );
  }

  protected get invalid() {
    const value = this.form.getRawValue();
    return (
      this.form.invalid ||
      !value.creditorName.trim() ||
      !value.presenterName.trim() !== !value.presenterIdentifier.trim() ||
      (this.ibanRequired && !value.iban.trim())
    );
  }

  private async load(community = this.communityId()): Promise<boolean> {
    const request = ++this.request;
    this.loading.set(true);
    this.state.set(null);
    this.message.set('');
    try {
      const [state, accounts] = await Promise.all([
        this.session.get<SepaSettingsState>(this.path(community)),
        this.loadAccounts(community),
      ]);
      if (request !== this.request || community !== this.communityId()) return false;
      this.state.set(state);
      this.accounts.set(accounts);
      return true;
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar la configuració SEPA.`);
      return false;
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  private async loadAccounts(community: string) {
    const rows: AccountOption[] = [];
    for (let page = 1; page <= 20; page++) {
      const window = await this.session.get<{ items: AccountOption[]; hasNext: boolean }>(
        `/api/communities/${community}/bank-accounts?window=true&pageSize=100&page=${page}`,
      );
      rows.push(...window.items);
      if (!window.hasNext) break;
    }
    return rows;
  }

  protected edit() {
    const state = this.state();
    if (!state || this.busy()) return;
    this.form.reset({
      bankAccountId:
        state.bankAccountId ?? this.accounts().find((account) => account.isPreferred)?.id ?? '',
      creditorName: state.creditorName ?? '',
      creditorIdentifier: state.creditorIdentifier ?? '',
      presenterName: state.presenterName ?? '',
      presenterIdentifier: state.presenterIdentifier ?? '',
      iban: '',
    });
    this.message.set('');
    this.editing.set(true);
  }

  protected close() {
    this.editing.set(false);
    this.form.reset();
  }

  protected cancel() {
    this.close();
    this.message.set('');
  }

  protected reload() {
    this.close();
    void this.load();
  }

  protected async save() {
    const state = this.state();
    if (!state || this.busy() || !this.editing() || this.invalid) return;
    const community = this.communityId();
    const value = this.form.getRawValue();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(community),
        {
          expectedVersion: state.version,
          bankAccountId: value.bankAccountId,
          creditorName: value.creditorName.trim(),
          creditorIdentifier: value.creditorIdentifier.trim().toUpperCase(),
          presenterName: value.presenterName.trim() || null,
          presenterIdentifier: value.presenterIdentifier.trim().toUpperCase() || null,
          iban: value.iban.trim() || null,
        },
        'PUT',
      );
      if (community !== this.communityId()) return;
      this.close();
      if (await this.load(community))
        this.message.set($localize`Configuració SEPA desada. La versió anterior es conserva.`);
    } catch (error) {
      if (community === this.communityId())
        this.message.set(
          apiErrorMessage(error, $localize`No s’ha pogut desar la configuració SEPA.`),
        );
    } finally {
      this.busy.set(false);
    }
  }
}
