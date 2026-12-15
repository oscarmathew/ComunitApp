import { YearEndReview } from './year-end-review';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  OnInit,
  output,
  signal,
} from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { communityClock } from './shared/community-clock';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { PageWindow } from './shared/table-view';
import { BudgetPart, budgetComposition } from './budget-composition';
import { applicable, elapsed, execution, Period } from './budget-execution';

interface Expenses {
  categories: { id: string; name: string; count: number; total: string }[];
  rows: PageWindow<{
    id: string;
    categoryId: string;
    date: string;
    description: string;
    amount: string;
    remaining: string;
  }>;
}
interface Snapshot {
  entry: { reserveRate: string | null };
  lines: BudgetPart[];
}

@Component({
  selector: 'app-budget-tracking',
  imports: [YearEndReview, ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './budget-tracking.html',
})
export class BudgetTracking implements OnInit {
  readonly communityId = input.required<string>();
  readonly timeZone = input.required<string>();
  readonly entries = input.required<Period[]>();
  readonly plan = output<void>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly periods = computed(() => {
    const byStart = new Map(
      this.entries()
        .filter((e) => e.approved)
        .map((e) => [e.start, e]),
    );
    return [...byStart.values()].sort((a, b) => b.start.localeCompare(a.start));
  });
  protected readonly reviewing = signal(false);
  protected readonly period = signal<Period | null>(null);
  protected readonly cutoff = new FormControl('', { nonNullable: true });
  protected readonly summary = signal<
    | (ReturnType<typeof execution> & {
        version: number;
        date: string;
        elapsed: number;
        reserve: bigint | null;
      })
    | null
  >(null);
  protected readonly message = signal('');
  protected readonly selected = signal('');
  protected readonly details = signal<Expenses['rows'] | null>(null);
  protected readonly detailError = signal(false);
  protected readonly format = new Intl.NumberFormat('ca');
  private request = 0;
  private detailRequest = 0;
  private today = '';
  private get base() {
    return '/api/communities/' + this.communityId();
  }

  ngOnInit() {
    const timeZone = communityClock('ca', this.timeZone()).zone;
    this.today = new Intl.DateTimeFormat('sv-SE', { timeZone }).format(new Date());
    const periods = this.periods();
    const initial = periods.find((e) => e.start <= this.today) ?? periods.at(-1);
    if (initial) this.choose(initial.start);
  }

  protected choose(start: string) {
    const period = this.periods().find((e) => e.start === start);
    if (!period) return;
    this.period.set(period);
    this.cutoff.setValue(this.today < start || this.today > period.end ? period.end : this.today);
    void this.refresh();
  }

  private url(start: string, date: string) {
    return this.base + '/expense-report?from=' + start + '&to=' + date;
  }

  protected async refresh() {
    const period = this.period();
    if (!period) return;
    const date = this.cutoff.value;
    const token = ++this.request;
    this.close();
    this.summary.set(null);
    this.message.set('');
    if (!date || date < period.start || date > period.end) {
      this.message.set($localize`Tria una data dins de l’exercici.`);
      return;
    }
    const version = applicable(this.entries(), period.start, date);
    if (!version) {
      this.message.set($localize`Encara no hi havia cap pressupost vigent en aquesta data.`);
      return;
    }
    try {
      const [snapshot, report] = await Promise.all([
        this.session.get<Snapshot>(this.base + '/budgets/' + period.start + '/' + version.version),
        this.session.get<Expenses>(this.url(period.start, date) + '&pageSize=1'),
      ]);
      if (token !== this.request || this.destroy.destroyed) return;
      const rate = snapshot.entry.reserveRate;
      const result = budgetComposition(snapshot.lines, rate, '');
      if (result.error) throw new Error('Invalid budget');
      this.summary.set({
        ...execution(snapshot.lines, report.categories),
        version: version.version,
        date,
        elapsed: elapsed(period.start, period.end, date),
        reserve: rate === null ? null : result.reserve!,
      });
    } catch {
      if (token === this.request && !this.destroy.destroyed)
        this.message.set($localize`No s’ha pogut carregar el seguiment. Torna-ho a provar.`);
    }
  }

  protected close() {
    this.detailRequest++;
    this.selected.set('');
    this.details.set(null);
  }

  protected async show(id: string, page = 1) {
    const summary = this.summary(),
      period = this.period();
    if (!summary || !period) return;
    const token = ++this.detailRequest;
    this.selected.set(id);
    this.details.set(null);
    this.detailError.set(false);
    try {
      const data = await this.session.get<Expenses>(
        this.url(period.start, summary.date) +
          '&categoryId=' +
          encodeURIComponent(id) +
          '&pageSize=10&page=' +
          page,
      );
      if (token !== this.detailRequest || this.destroy.destroyed) return;
      if (data.rows.items.some((row) => row.categoryId !== id))
        throw new Error('Unexpected category');
      this.details.set(data.rows);
    } catch {
      if (token === this.detailRequest && !this.destroy.destroyed) this.detailError.set(true);
    }
  }

  protected money(value: bigint) {
    const absolute = value < 0n ? -value : value;
    return (
      (value < 0n ? '−' : '') +
      this.format.format(absolute / 100n) +
      ',' +
      String(absolute % 100n).padStart(2, '0') +
      ' €'
    );
  }
}
