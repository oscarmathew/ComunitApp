import { Component, OnChanges, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';
import { ZardCheckboxComponent } from './shared/checkbox';

interface Target {
  id: string;
  description: string;
  category: string;
  date: string;
  available: string;
  priorYear: boolean;
}
export interface SupplierCreditEntry {
  batch: string;
  row: string;
  date: string;
  id: string;
  expense: string;
  description: string;
  amount: string;
  priorYear: boolean;
  reason: string;
  reversal: string | null;
}
interface Review {
  available: string;
  revision: number;
  duplicate: boolean;
  options: PageWindow<Target>;
  history: SupplierCreditEntry[];
}
function cents(value: string) {
  return /^\d{1,26}([.,]\d{1,2})?$/.test(value)
    ? BigInt(value.replace(',', '.').split('.')[0]) * 100n +
        BigInt((value.split(/[.,]/)[1] ?? '').padEnd(2, '0'))
    : 0n;
}

@Component({
  selector: 'app-supplier-credits',
  imports: [ReactiveFormsModule, CivilDatePipe, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './supplier-credits.html',
})
export class SupplierCredits implements OnChanges {
  readonly endpoint = input.required<string>();
  readonly changed = output<void>();
  readonly viewExpense = output<string>();
  private readonly session = inject(SessionService);
  private readonly builder = inject(FormBuilder).nonNullable;
  protected readonly search = this.builder.control('');
  protected readonly review = signal<Review | null>(null);
  protected readonly target = signal<Target | null>(null);
  protected readonly reversing = signal<SupplierCreditEntry | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = this.builder.group({
    amount: [''],
    reason: ['', [Validators.required, Validators.pattern(/\S/), Validators.maxLength(1000)]],
    duplicate: [false],
  });
  private request = 0;
  private retry?: { signature: string; requestId: string };
  private term = '';
  ngOnChanges() {
    this.search.reset();
    void this.load();
  }
  protected select(target: Target | null, entry: SupplierCreditEntry | null = null) {
    this.target.set(target);
    this.reversing.set(entry);
    this.error.set('');
    this.form.reset();
    const available = this.review()?.available;
    if (target && available)
      this.form.controls.amount.setValue(
        (cents(target.available) < cents(available) ? target.available : available).replace(
          '.',
          ',',
        ),
      );
  }
  protected async load(page = 1) {
    const current = ++this.request;
    this.select(null);
    this.review.set(null);
    this.busy.set(true);
    if (page === 1) this.term = this.search.value.trim();
    try {
      const data = await this.session.get<Review>(
        this.endpoint() + '?page=' + page + '&pageSize=5&search=' + encodeURIComponent(this.term),
      );
      if (current === this.request) this.review.set(data);
    } catch (e) {
      if (current === this.request)
        this.error.set(apiErrorMessage(e, $localize`No s’han pogut consultar els abonaments.`));
    } finally {
      if (current === this.request) this.busy.set(false);
    }
  }
  protected validAmount() {
    const value = cents(this.form.controls.amount.value);
    return (
      value > 0n &&
      value <= cents(this.review()?.available ?? '') &&
      value <= cents(this.target()?.available ?? '')
    );
  }
  protected async submit() {
    const data = this.review(),
      target = this.target(),
      entry = this.reversing(),
      values = this.form.getRawValue();
    if (
      !data ||
      this.busy() ||
      this.form.invalid ||
      (!entry && (!target || !this.validAmount() || (data.duplicate && !values.duplicate)))
    )
      return;
    const reason = values.reason.trim();
    const current = this.request;
    this.error.set('');
    this.busy.set(true);
    try {
      if (entry)
        await this.session.post(this.endpoint() + '/' + entry.id + '/reversals', { reason });
      else if (target) {
        const input = {
          expense: target.id,
          revision: data.revision,
          amount: values.amount.replace(',', '.'),
          available: target.available,
          priorYear: target.priorYear,
          reason,
          acknowledgeDuplicate: values.duplicate,
        };
        const signature = JSON.stringify([this.endpoint(), input]);
        if (this.retry?.signature !== signature)
          this.retry = { signature, requestId: crypto.randomUUID() };
        await this.session.post(this.endpoint(), { ...input, requestId: this.retry.requestId });
      }
      if (current !== this.request) return;
      this.changed.emit();
      await this.load();
    } catch (e) {
      if (current === this.request)
        this.error.set(
          apiErrorMessage(
            e,
            $localize`No s’ha pogut desar l’abonament. Actualitza les dades i revisa els imports.`,
          ),
        );
    } finally {
      if (current === this.request) this.busy.set(false);
    }
  }
}
