import { Component, computed, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { CivilDatePipe } from './shared/civil-date.pipe';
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
}
export interface Order {
  endToEndId: string;
  remaining: string | null;
  history: OrderEvent[];
  payments: {
    allocation: string;
    paidOn: string;
    creditAmount: string;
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

export function orderStatus(order: Order) {
  const last = order.history.at(-1);
  if (last?.kind === 'Matched') {
    const payment = order.payments.find((p) => p.allocation === last.allocation);
    if (!payment) return $localize`Imputació anul·lada`;
    return payment.bankReturn
      ? $localize`Devolució pendent de revisió`
      : $localize`Cobrat i conciliat`;
  }
  return !last || last.kind === 'Corrected' ? $localize`Pendent de resultat` : labels[last.kind];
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
  readonly closed = output();
  readonly save = output<OrderInput>();
  protected readonly labels = labels;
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
