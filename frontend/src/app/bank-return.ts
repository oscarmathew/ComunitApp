import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { ZardCheckboxComponent } from './shared/checkbox';
import { UI_IMPORTS } from './shared/ui-imports';

interface Receipt {
  propertyName: string;
  payerName: string;
  reference: string | null;
  paidOn: string;
  dueDate: string;
}

interface Option extends Receipt {
  allocation: string;
  description: string;
}
interface Fee {
  id: string;
  description: string;
  date: string;
  amount: string;
}
interface Entry extends Receipt {
  id: string;
  reason: string;
  feeAmount: string | null;
  feeDescription: string | null;
  cancellation: string | null;
}
interface Review {
  options: Option[];
  fees: Fee[];
  history: Entry[];
  duplicate: boolean;
  moreOptions: boolean;
  moreFees: boolean;
}

@Component({
  selector: 'app-bank-return',
  imports: [ReactiveFormsModule, CivilDatePipe, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './bank-return.html',
})
export class BankReturn {
  readonly endpoint = input.required<string>();
  readonly changed = output<void>();
  private readonly session = inject(SessionService);
  protected readonly data = signal<Review | null>(null);
  protected readonly selected = signal<Option | null>(null);
  protected readonly fee = signal<Fee | null>(null);
  protected readonly reason = new FormControl('', { nonNullable: true });
  protected readonly acknowledged = new FormControl(false, { nonNullable: true });
  protected readonly cancelling = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly ordinary = $localize`Quota ordinària`;
  protected page = 1;
  private request = 0;
  private requestId = '';

  constructor() {
    effect(() => {
      const endpoint = this.endpoint();
      untracked(() => {
        this.reset();
        this.busy.set(false);
        void this.load(1, endpoint);
      });
    });
  }

  private reset() {
    this.selected.set(null);
    this.fee.set(null);
    this.cancelling.set(false);
    this.acknowledged.reset();
    this.reason.reset();
    this.requestId = crypto.randomUUID();
  }

  protected async load(page: number, endpoint = this.endpoint()) {
    const request = ++this.request;
    this.data.set(null);
    this.error.set('');
    try {
      const review = await this.session.get<Review>(endpoint + '?page=' + page);
      if (request !== this.request || endpoint !== this.endpoint()) return;
      this.page = page;
      this.data.set(review);
    } catch {
      if (request === this.request)
        this.error.set($localize`No s’han pogut consultar els cobraments.`);
    }
  }

  protected choosePayment(event: Event) {
    this.selected.set(
      this.data()?.options.find(
        (o) => o.allocation === (event.target as HTMLSelectElement).value,
      ) ?? null,
    );
  }

  protected chooseFee(event: Event) {
    this.fee.set(
      this.data()?.fees.find((f) => f.id === (event.target as HTMLSelectElement).value) ?? null,
    );
  }

  protected async submit() {
    const review = this.data();
    const reason = this.reason.value.trim();
    if (this.busy() || !review || !reason) return;
    const active = review.history.find((h) => !h.cancellation);
    if (
      active
        ? !this.cancelling()
        : !this.selected() || (review.duplicate && !this.acknowledged.value)
    )
      return;
    const endpoint = this.endpoint();
    this.busy.set(true);
    this.error.set('');
    try {
      if (active) {
        await this.session.post(endpoint + '/' + active.id + '/cancellations', { reason });
      } else {
        await this.session.post(endpoint, {
          requestId: this.requestId,
          allocation: this.selected()!.allocation,
          reason,
          fee: this.fee()?.id ?? null,
          acknowledgeDuplicate: this.acknowledged.value,
        });
      }
      if (endpoint !== this.endpoint()) return;
      this.reset();
      this.changed.emit();
      if (!active) await this.load(1);
    } catch {
      if (endpoint === this.endpoint()) {
        this.reset();
        await this.load(1);
        this.error.set(
          $localize`No s’ha pogut confirmar. Revisa l’historial, els cobraments i el saldo pendent.`,
        );
      }
    } finally {
      if (endpoint === this.endpoint()) this.busy.set(false);
    }
  }
}
