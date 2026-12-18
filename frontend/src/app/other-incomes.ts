import { Component, LOCALE_ID, OnChanges, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { communityClock } from './shared/community-clock';
import { UI_IMPORTS } from './shared/ui-imports';
import { ZardCheckboxComponent } from './shared/checkbox';

interface Entry {
  id: string;
  amount: string;
  reason: string;
  actor: string;
  actorName?: string | null;
  reversedByName?: string | null;
  recordedAt: string;
  reversal: string | null;
  reversedAt: string | null;
}
interface Review {
  available: string;
  revision: number;
  duplicate: boolean;
  history: Entry[];
}
function cents(value: string) {
  if (!/^\d{1,26}([.,]\d{1,2})?$/.test(value)) return 0n;
  const [whole, fraction = ''] = value.split(/[.,]/);
  return BigInt(whole) * 100n + BigInt(fraction.padEnd(2, '0'));
}

@Component({
  selector: 'app-other-incomes',
  imports: [ReactiveFormsModule, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './other-incomes.html',
})
export class OtherIncomes implements OnChanges {
  readonly endpoint = input.required<string>();
  readonly changed = output<void>();
  readonly timeZone = input<string>();
  private readonly locale = inject(LOCALE_ID);
  protected readonly administrator = $localize`Administració`;
  protected recorded(value: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(value));
  }
  private readonly session = inject(SessionService);
  private readonly builder = inject(FormBuilder).nonNullable;
  protected readonly review = signal<Review | null>(null);
  protected readonly reversing = signal<Entry | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = this.builder.group({
    amount: [''],
    reason: ['', [Validators.required, Validators.pattern(/\S/), Validators.maxLength(1000)]],
    confirmed: [false, Validators.requiredTrue],
    duplicate: [false],
  });
  private request = 0;
  private retry?: { signature: string; requestId: string };

  ngOnChanges() {
    this.retry = undefined;
    void this.load();
  }

  protected async load() {
    const current = ++this.request;
    this.review.set(null);
    this.reversing.set(null);
    this.form.reset();
    this.error.set('');
    this.busy.set(true);
    try {
      const review = await this.session.get<Review>(this.endpoint());
      if (current !== this.request) return;
      this.review.set(review);
      this.form.controls.amount.setValue(review.available.replace('.', ','));
    } catch (error) {
      if (current === this.request)
        this.error.set(
          apiErrorMessage(error, $localize`No s’han pogut consultar els altres ingressos.`),
        );
    } finally {
      if (current === this.request) this.busy.set(false);
    }
  }

  protected reverse(entry: Entry | null) {
    this.reversing.set(entry);
    this.form.reset({ amount: this.review()?.available.replace('.', ',') ?? '' });
    this.error.set('');
  }

  protected validAmount() {
    const amount = cents(this.form.controls.amount.value);
    return amount > 0n && amount <= cents(this.review()?.available ?? '');
  }

  protected async submit() {
    const review = this.review();
    const entry = this.reversing();
    const value = this.form.getRawValue();
    if (
      !review ||
      this.busy() ||
      this.form.invalid ||
      (!entry && (!this.validAmount() || (review.duplicate && !value.duplicate)))
    )
      return;
    const current = this.request;
    this.busy.set(true);
    this.error.set('');
    try {
      if (entry) {
        await this.session.post(this.endpoint() + '/' + entry.id + '/reversals', {
          reason: value.reason.trim(),
        });
      } else {
        const input = {
          revision: review.revision,
          available: review.available,
          amount: value.amount.replace(',', '.'),
          reason: value.reason.trim(),
          confirmed: value.confirmed,
          acknowledgeDuplicate: value.duplicate,
        };
        const signature = JSON.stringify([this.endpoint(), input]);
        if (this.retry?.signature !== signature)
          this.retry = { signature, requestId: crypto.randomUUID() };
        await this.session.post(this.endpoint(), { ...input, requestId: this.retry.requestId });
      }
      if (current !== this.request) return;
      this.changed.emit();
      await this.load();
    } catch (error) {
      if (current === this.request)
        this.error.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar. Actualitza les dades i revisa el disponible.`,
          ),
        );
    } finally {
      if (current === this.request) this.busy.set(false);
    }
  }
}
