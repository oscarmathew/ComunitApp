import { HttpErrorResponse } from '@angular/common/http';
import { NgTemplateOutlet } from '@angular/common';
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
import { IndicatorRowKind, IndicatorRows } from './indicator-rows';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { formatEuros } from './shared/euros';
import { UI_IMPORTS } from './shared/ui-imports';

export interface AccountIndicators {
  id: string;
  name: string;
  movementsUntil: string | null;
  lastImportAt: string | null;
  movements: number;
  pending: number;
  errors: number;
  undatedErrors: number;
  openingBalance: string | null;
  closingBalance: string | null;
  netMovement: string;
  difference: string | null;
  duplicateGroups: number;
  duplicates: { date: string; amount: string; description: string; rows: number }[];
}
export interface Indicators {
  start: string;
  end: string;
  today: string;
  cutOff: string;
  closed: boolean;
  accounts: AccountIndicators[];
}
interface BudgetPeriod {
  start: string;
  end: string;
  version: number;
}

@Component({
  selector: 'app-financial-indicators',
  imports: [CivilDatePipe, IndicatorRows, NgTemplateOutlet, ...UI_IMPORTS],
  templateUrl: './financial-indicators.html',
  styleUrl: './finance-dashboard.css',
})
export class FinancialIndicators {
  readonly communityId = input.required<string>();
  readonly timeZone = input<string>();
  readonly navigate = output<'budget' | 'imports'>();
  readonly movement = output<{ batch: string; row: string }>();
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  private readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly data = signal<Indicators | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'missing' | 'unavailable' | 'failed'>(
    'loading',
  );
  protected readonly drill = signal<{ account: AccountIndicators; kind: IndicatorRowKind } | null>(
    null,
  );
  /** Explicit choice; null keeps the year the server selects by default. */
  protected readonly selected = signal<string | null>(null);
  private readonly periods = signal<{ start: string; end: string }[]>([]);
  private readonly today = signal<string | null>(null);
  protected readonly years = computed(() => {
    const today = this.today();
    return this.periods().filter((year) => !today || year.start <= today);
  });
  protected readonly shown = computed(() => this.selected() ?? this.data()?.start ?? null);
  private request = 0;
  private generation = 0;
  protected readonly failure = $localize`No s’han pogut carregar els indicadors.`;

  constructor() {
    effect(() => {
      this.communityId();
      untracked(() => this.reset());
    });
  }

  private reset() {
    this.generation++;
    this.selected.set(null);
    this.periods.set([]);
    this.today.set(null);
    void this.load();
    void this.loadYears();
  }

  protected choose(start: string) {
    if (start === this.shown()) return;
    this.selected.set(start);
    void this.load();
  }

  protected async load() {
    const current = ++this.request;
    const start = this.selected();
    this.state.set('loading');
    this.data.set(null);
    this.drill.set(null);
    const query = start ? '?' + new URLSearchParams({ start }) : '';
    try {
      const result = await this.session.get<Indicators>(
        `/api/communities/${this.communityId()}/financial-indicators${query}`,
      );
      if (current !== this.request) return;
      this.today.set(result.today);
      this.data.set(result);
      this.state.set('ready');
    } catch (error) {
      if (current !== this.request) return;
      const notFound = error instanceof HttpErrorResponse && error.status === 404;
      this.state.set(notFound ? (start ? 'unavailable' : 'missing') : 'failed');
    }
  }

  private async loadYears() {
    const generation = this.generation;
    try {
      const entries = await this.session.get<BudgetPeriod[]>(
        `/api/communities/${this.communityId()}/budgets`,
      );
      if (generation !== this.generation) return;
      const latest = new Map<string, BudgetPeriod>();
      for (const entry of entries)
        if ((latest.get(entry.start)?.version ?? 0) < entry.version) latest.set(entry.start, entry);
      this.periods.set(
        [...latest.values()]
          .sort((a, b) => b.start.localeCompare(a.start))
          .map(({ start, end }) => ({ start, end })),
      );
    } catch {
      // The card still works with the server's default year when the list cannot be read.
      if (generation === this.generation) this.periods.set([]);
    }
  }

  protected status(year: Indicators) {
    if (year.closed) return $localize`Tancat`;
    return year.end < year.today ? $localize`Pendent de tancar` : $localize`En curs`;
  }

  protected openingDate(start: string) {
    const date = new Date(start + 'T00:00:00Z');
    date.setUTCDate(date.getUTCDate() - 1);
    return date.toISOString().slice(0, 10);
  }

  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }

  protected show(account: AccountIndicators, kind: IndicatorRowKind) {
    this.drill.set({ account, kind });
  }

  protected countLabel(kind: IndicatorRowKind, account: string, value: number) {
    switch (kind) {
      case 'pending':
        return $localize`Mostra els ${value}:count: moviments pendents de ${account}:account:`;
      case 'errors':
        return $localize`Mostra les files amb errors de ${account}:account:`;
      default:
        return $localize`Mostra els ${value}:count: grups de possibles duplicats de ${account}:account:`;
    }
  }

  protected euros(value: string) {
    return formatEuros(value, this.locale);
  }
}
