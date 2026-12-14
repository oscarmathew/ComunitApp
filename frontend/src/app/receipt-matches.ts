import { LOCALE_ID, computed } from '@angular/core';
import { communityClock } from './shared/community-clock';
import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { PageWindow } from './shared/table-view';
import { ZardCheckboxComponent } from './shared/checkbox';
import { HttpErrorResponse } from '@angular/common/http';
import { UI_IMPORTS } from './shared/ui-imports';

interface Receipt {
  id: string;
  propertyId: string;
  version: number;
  kind: 'Ordinary' | 'Assessment';
  propertyName: string;
  payerName: string;
  dueDate: string;
  amount: string;
  reference: string | null;
  remaining: string;
}

interface ReceiptEntry {
  id: string;
  propertyName: string;
  payerName: string;
  dueDate: string;
  amount: string;
  reference: string | null;
  recordedAt: string;
  reason: string | null;
  reversedAt: string | null;
  returnReason: string | null;
}

interface Expense {
  id: string;
  description: string;
  category: string;
  date: string;
  remaining: string;
}

export interface ExpensePayment {
  batch: string;
  debit: string;
  id: string;
  description: string;
  date: string;
  account: string;
  amount: string;
  recordedAt: string;
  reason: string | null;
  reversedAt: string | null;
}

type Candidate = Receipt | Expense;
interface ExpenseReview {
  options: PageWindow<Expense>;
  duplicate: boolean;
  linkedExpense: string | null;
  history: ExpensePayment[];
  available: string;
  revision: number;
}

interface Review extends PageWindow<Candidate> {
  available: string;
  revision: number;
  possibleDuplicate: boolean;
  history: (ReceiptEntry | ExpensePayment)[];
  linkedExpense?: string | null;
}

function cents(value: string) {
  if (!/^\d{1,26}([.,]\d{1,2})?$/.test(value)) return -1n;
  const [whole, fraction = ''] = value.split(/[.,]/);
  return BigInt(whole + fraction.padEnd(2, '0'));
}

function euros(value: bigint) {
  return String(value / 100n) + ',' + String(value % 100n).padStart(2, '0');
}

@Component({
  selector: 'app-receipt-matches',
  imports: [ZardCheckboxComponent, ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './receipt-matches.html',
})
export class ReceiptMatches {
  readonly outgoing = input(false);
  readonly endpoint = input.required<string>();
  readonly timeZone = input('UTC');
  private readonly locale = inject(LOCALE_ID);
  private readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected instant(at: string) {
    return this.clock().formatter.format(new Date(at));
  }
  private readonly session = inject(SessionService);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly results = signal<Review | null>(null);
  protected readonly failed = signal(false);
  readonly changed = output<void>();
  protected readonly ordinary = $localize`Quota ordinària`;
  protected readonly lines = signal<{ item: Candidate; amount: FormControl<string> }[]>([]);
  protected readonly acknowledge = new FormControl(false, { nonNullable: true });
  protected readonly reason = new FormControl('', { nonNullable: true });
  protected readonly reversing = signal('');
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  private revision = -1;
  private requestKey = '';
  private payload = '';
  private term = '';
  private request = 0;

  constructor() {
    effect(() => {
      const endpoint = this.endpoint();
      untracked(() => {
        this.reset();
        this.message.set('');
        this.busy.set(false);
        this.search.reset();
        this.term = '';
        void this.load(1, endpoint);
      });
    });
  }

  private reset() {
    this.lines.set([]);
    this.reversing.set('');
    this.reason.reset();
    this.acknowledge.reset();
    this.revision = -1;
    this.requestKey = '';
  }

  protected key(item: Candidate) {
    return 'kind' in item ? item.kind + item.propertyId + item.id : item.id;
  }

  protected selected(item: Candidate) {
    return this.lines().some((l) => this.key(l.item) === this.key(item));
  }

  protected balance() {
    let available = cents(this.results()?.available ?? '');
    for (const line of this.lines()) {
      const amount = cents(line.amount.value);
      if (amount <= 0n || amount > cents(line.item.remaining) || amount > available) return null;
      available -= amount;
    }
    return available < 0n ? null : euros(available);
  }

  protected add(item: Candidate) {
    const balance = this.balance();
    if (!balance || balance === '0,00' || this.selected(item)) return;
    const available = cents(balance);
    const remaining = cents(item.remaining);
    const amount = new FormControl(euros(available < remaining ? available : remaining), {
      nonNullable: true,
    });
    this.lines.update((lines) => [...lines, { item, amount }]);
  }

  protected remove(index: number) {
    this.lines.update((lines) => lines.filter((_, i) => i !== index));
  }

  protected async confirm() {
    const review = this.results();
    if (
      !review ||
      !this.lines().length ||
      this.balance() === null ||
      (review.possibleDuplicate && !this.acknowledge.value)
    )
      return;
    const lines = this.lines().map(({ item, amount }) => ({
      ...('kind' in item
        ? { id: item.id, propertyId: item.propertyId, version: item.version, kind: item.kind }
        : { expense: item.id }),
      remaining: item.remaining,
      amount: euros(cents(amount.value)).replace(',', '.'),
    }));
    const body = { revision: review.revision, lines, acknowledgeDuplicate: this.acknowledge.value };
    const payload = JSON.stringify(body);
    if (!this.requestKey || payload !== this.payload) this.requestKey = crypto.randomUUID();
    this.payload = payload;
    await this.write('', { ...body, requestId: this.requestKey });
  }

  protected async reverse() {
    const reason = this.reason.value.trim();
    if (!this.reversing() || !reason) return;
    await this.write('/' + this.reversing() + '/reversals', { reason });
  }

  private async write(path: string, body: object) {
    if (this.busy()) return;
    this.busy.set(true);
    this.message.set('');
    const endpoint = this.endpoint();
    try {
      await this.session.post(endpoint + path, body);
      if (endpoint !== this.endpoint()) return;
      this.reset();
      this.search.reset();
      this.term = '';
      this.changed.emit();
      await this.load(1);
      this.message.set(
        path
          ? $localize`Assignació desfeta.`
          : this.outgoing()
            ? $localize`Pagament registrat.`
            : $localize`Cobrament registrat.`,
      );
    } catch (error) {
      if (endpoint !== this.endpoint()) return;
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.reset();
        await this.load(1);
        this.message.set($localize`Revisa els imports actualitzats abans de confirmar.`);
      } else
        this.message.set(
          $localize`No s’ha pogut confirmar l’operació. Revisa l’historial abans de tornar-ho a provar.`,
        );
    } finally {
      if (endpoint === this.endpoint()) this.busy.set(false);
    }
  }

  protected filter() {
    this.term = this.search.value.trim();
    void this.load(1);
  }

  protected async load(page: number, endpoint = this.endpoint()) {
    const request = ++this.request;
    this.results.set(null);
    this.failed.set(false);
    try {
      const query = '?page=' + page + '&search=' + encodeURIComponent(this.term);
      let result: Review;
      if (this.outgoing()) {
        const { options, duplicate, ...state } = await this.session.get<ExpenseReview>(
          endpoint + query,
        );
        result = { ...options, ...state, possibleDuplicate: duplicate };
      } else {
        result = await this.session.get<Review>(endpoint + '/candidates' + query);
      }
      if (request !== this.request || endpoint !== this.endpoint()) return;
      if (this.revision >= 0 && this.revision !== result.revision) {
        this.reset();
        this.message.set($localize`El moviment ha canviat. Revisa el nou saldo.`);
      }
      this.revision = result.revision;
      this.results.set(result);
    } catch {
      if (request === this.request && endpoint === this.endpoint()) this.failed.set(true);
    }
  }
}
