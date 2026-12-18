import { Component, LOCALE_ID, computed, inject, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { ZardCheckboxComponent } from './shared/checkbox';
import { UI_IMPORTS } from './shared/ui-imports';

type Result = 'Matched' | 'Rejected' | 'Cancelled' | 'Returned' | 'Corrected';
interface OrderEvent {
  version: number;
  kind: Result;
  allocation: string | null;
  reason: string;
  evidence: string;
  recordedAt: string;
  actorName?: string | null;
}
export interface Order {
  endToEndId: string;
  remaining: string | null;
  history: OrderEvent[];
  payments: {
    allocation: string;
    paidOn: string;
    creditAmount: string;
    allocatedAmount: string;
    bankReference: string;
    rowNumber: number;
    sourceRow: string;
    bankReturn: string | null;
    returnReason: string | null;
  }[];
}
export interface OrderInput {
  version: number;
  kind: Result;
  allocation: string | null;
  bankReturn: string | null;
  reason: string;
  evidence: string;
  confirmed: boolean;
}

const labels = {
  Matched: $localize`Cobrament vinculat`,
  Rejected: $localize`Rebuig definitiu`,
  Cancelled: $localize`Cancel·lació definitiva`,
  Returned: $localize`Devolució revisada`,
  Corrected: $localize`Rectificació`,
};

const statuses = {
  Pending: $localize`Pendent de resultat`,
  Paid: $localize`Cobrat i conciliat`,
  Rejected: labels.Rejected,
  Cancelled: labels.Cancelled,
  Review: $localize`Devolució pendent de revisió`,
  Returned: labels.Returned,
  Reversed: $localize`Imputació anul·lada`,
};

export type OrderResult = keyof typeof statuses;

export function orderResult(order?: Order | null): OrderResult {
  const last = order?.history.at(-1);
  if (!last || last.kind === 'Corrected') return 'Pending';
  if (last.kind !== 'Matched') return last.kind;
  const payment = order?.payments.find((p) => p.allocation === last.allocation);
  if (!payment) return 'Reversed';
  return payment.bankReturn ? 'Review' : 'Paid';
}

export function orderStatus(order: Order) {
  return statuses[orderResult(order)];
}

@Component({
  selector: 'app-sepa-order',
  templateUrl: './sepa-order.html',
  imports: [ReactiveFormsModule, CivilDatePipe, ZardCheckboxComponent, ...UI_IMPORTS],
})
export class SepaOrder {
  readonly order = input.required<Order>();
  readonly description = input.required<string>();
  readonly submitted = input.required<boolean>();
  readonly busy = input.required<boolean>();
  readonly error = input.required<string>();
  readonly timeZone = input('');
  readonly closed = output();
  readonly save = output<OrderInput>();
  private readonly locale = inject(LOCALE_ID);
  protected readonly labels = labels;
  protected readonly administratorLabel = $localize`Administrador`;
  protected readonly title = $localize`Revisa l’ordre SEPA`;
  protected readonly latest = computed(() => this.order().history.at(-1));
  protected readonly linked = computed(() =>
    this.order().payments.find((p) => p.allocation === this.latest()?.allocation),
  );
  protected readonly pending = computed(
    () => !this.latest() || this.latest()?.kind === 'Corrected',
  );
  protected readonly form = new FormGroup({
    action: new FormControl('', { nonNullable: true, validators: Validators.required }),
    evidence: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/), Validators.maxLength(250)],
    }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/), Validators.maxLength(1000)],
    }),
    confirmed: new FormControl(false, { nonNullable: true, validators: Validators.requiredTrue }),
  });
  protected eur(value: string) {
    return money(cents(value));
  }
  protected recorded(value: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(value));
  }
  protected submit() {
    if (this.busy() || this.form.invalid) return;
    const { action, reason, evidence, confirmed } = this.form.getRawValue();
    const payment = this.order().payments.find((p) => p.allocation === action);
    const kind = payment ? 'Matched' : (action as Result);
    this.save.emit({
      version: this.latest()?.version ?? 0,
      kind,
      allocation: payment?.allocation ?? null,
      bankReturn: kind === 'Returned' ? (this.linked()?.bankReturn ?? null) : null,
      reason: reason.trim(),
      evidence: evidence.trim(),
      confirmed,
    });
  }
}
