import {
  Component,
  DestroyRef,
  inject,
  input,
  LOCALE_ID,
  OnInit,
  output,
  signal,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { SessionService } from './session.service';
import { ZardCheckboxComponent } from './shared/checkbox';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { UI_IMPORTS } from './shared/ui-imports';

interface Mismatch {
  id: string;
  property: string;
  propertyName: string;
  payerName: string;
  dueDate: string;
  amount: string;
  remaining: string;
  accountId: string;
  accountName: string;
  version: number;
  blocker: 'batch' | 'paid' | null;
}
interface Review {
  profileAccountId: string | null;
  accounts: { id: string; name: string }[];
  items: Mismatch[];
  truncated: boolean;
}
interface Revision {
  version: number;
  accountId: string;
  accountName: string;
  previousAccountName: string | null;
  reason: string | null;
  actor: string;
  actorName: string | null;
  recordedAt: string;
}

/** A1 regularisation: moves unpaid quotas issued for an old collection account, one by one and with a reason. */
@Component({
  selector: 'app-receipt-accounts',
  imports: [ReactiveFormsModule, CivilDatePipe, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './receipt-accounts.html',
})
export class ReceiptAccounts implements OnInit {
  readonly communityId = input.required<string>();
  readonly timeZone = input.required<string>();
  readonly closed = output<void>();
  readonly changed = output<void>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly locale = inject(LOCALE_ID);
  protected readonly data = signal<Review | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly selected = signal<Mismatch | null>(null);
  protected readonly history = signal<{ row: Mismatch; items: Revision[] } | null>(null);
  protected readonly form = new FormGroup({
    accountId: new FormControl('', { nonNullable: true, validators: Validators.required }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/), Validators.maxLength(1000)],
    }),
    confirmed: new FormControl(false, { nonNullable: true, validators: Validators.requiredTrue }),
  });
  protected readonly blockers = {
    batch: $localize`Reservat en un lot SEPA. Cancel·la el lot abans de regularitzar-lo.`,
    paid: $localize`Té cobraments o devolucions. Revisa’ls abans de canviar el compte.`,
  };
  private signature = '';
  private requestId = '';
  private get base() {
    return `/api/communities/${this.communityId()}/receipts/ordinary`;
  }
  protected eur(value: string) {
    return money(cents(value));
  }
  protected instant(value: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(value));
  }
  protected accountName(review: Review, id: string | null) {
    return review.accounts.find((a) => a.id === id)?.name ?? '';
  }
  ngOnInit() {
    void this.load();
  }
  protected async load() {
    this.busy.set(true);
    this.error.set('');
    this.selected.set(null);
    this.history.set(null);
    try {
      const review = await this.session.get<Review>(`${this.base}/accounts/pending`);
      if (!this.destroy.destroyed) this.data.set(review);
    } catch {
      this.error.set($localize`No s’han pogut consultar les quotes pendents de regularitzar.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected choose(row: Mismatch | null) {
    if (this.busy()) return;
    this.error.set('');
    this.history.set(null);
    this.selected.set(row);
    const review = this.data();
    const target =
      row && review?.profileAccountId && review.profileAccountId !== row.accountId
        ? review.profileAccountId
        : '';
    this.form.reset({ accountId: target, reason: '', confirmed: false });
  }
  protected async showHistory(row: Mismatch) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.selected.set(null);
    try {
      const items = await this.session.get<Revision[]>(`${this.base}/${row.id}/accounts`);
      if (!this.destroy.destroyed) this.history.set({ row, items });
    } catch {
      this.error.set($localize`No s’ha pogut carregar l’historial del compte.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected async submit() {
    const row = this.selected(),
      review = this.data();
    if (!row || !review || row.blocker || this.busy() || this.form.invalid) return;
    const { accountId, reason, confirmed } = this.form.getRawValue();
    if (accountId === row.accountId || !review.accounts.some((a) => a.id === accountId)) return;
    const body = { version: row.version, accountId, reason: reason.trim(), confirmed };
    const signature = row.id + JSON.stringify(body);
    if (this.signature !== signature) {
      this.signature = signature;
      this.requestId = crypto.randomUUID();
    }
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.post(`${this.base}/${row.id}/accounts`, {
        ...body,
        requestId: this.requestId,
      });
      if (this.destroy.destroyed) return;
      this.changed.emit();
      this.busy.set(false);
      await this.load();
    } catch (error) {
      this.error.set(
        apiErrorMessage(
          error,
          $localize`No s’ha pogut regularitzar. Recarrega la llista per revisar l’estat del rebut.`,
        ),
      );
    } finally {
      this.busy.set(false);
    }
  }
}
