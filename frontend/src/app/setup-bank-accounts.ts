/// <reference types="@angular/localize" />
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow } from './shared/table-view';

interface BankAccount {
  id: string;
  name: string;
  currency: string;
}

// Compact onboarding view over the same bank account API used by Economia.
@Component({
  selector: 'app-setup-bank-accounts',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './setup-bank-accounts.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetupBankAccounts {
  readonly communityId = input.required<string>();
  readonly changed = output<void>();
  private readonly session = inject(SessionService);
  private request = 0;
  private requestId = crypto.randomUUID();
  protected readonly accounts = signal<BankAccount[]>([]);
  protected readonly hasMore = signal(false);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly form = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.request++);
    effect(() => {
      this.communityId();
      untracked(() => void this.load());
    });
  }

  private base(): string {
    return `/api/communities/${this.communityId()}/bank-accounts`;
  }

  private async load(): Promise<void> {
    const request = ++this.request;
    this.loading.set(true);
    this.message.set('');
    try {
      const result = await this.session.get<PageWindow<BankAccount>>(
        `${this.base()}?page=1&pageSize=50&search=&sortBy=name&descending=false`,
      );
      if (request !== this.request) return;
      this.accounts.set(result.items);
      this.hasMore.set(result.hasNext);
    } catch {
      if (request === this.request)
        this.message.set($localize`No s'han pogut carregar els comptes bancaris.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid) return;
    const request = this.request;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(this.base(), {
        name: this.form.controls.name.value.trim(),
        currency: 'EUR',
        requestId: this.requestId,
      });
      if (request !== this.request) return;
      this.requestId = crypto.randomUUID();
      this.form.reset();
      this.changed.emit();
      await this.load();
    } catch (error) {
      if (request === this.request)
        this.message.set(
          apiErrorMessage(error, $localize`No s'ha pogut crear el compte. El nom ha de ser únic.`),
        );
    } finally {
      if (request === this.request) this.busy.set(false);
    }
  }
}
