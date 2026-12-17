import { HttpErrorResponse } from '@angular/common/http';
import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  OnInit,
  output,
  signal,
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

@Component({
  selector: 'app-financial-indicators',
  imports: [CivilDatePipe, IndicatorRows, NgTemplateOutlet, ...UI_IMPORTS],
  templateUrl: './financial-indicators.html',
  styleUrl: './finance-dashboard.css',
})
export class FinancialIndicators implements OnInit {
  readonly communityId = input.required<string>();
  readonly timeZone = input<string>();
  readonly navigate = output<'budget' | 'imports'>();
  readonly movement = output<{ batch: string; row: string }>();
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  private readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly data = signal<Indicators | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'missing' | 'failed'>('loading');
  protected readonly drill = signal<{ account: AccountIndicators; kind: IndicatorRowKind } | null>(
    null,
  );
  private request = 0;
  protected readonly failure = $localize`No s’han pogut carregar els indicadors.`;

  ngOnInit() {
    void this.load();
  }

  protected async load() {
    const current = ++this.request;
    this.state.set('loading');
    this.data.set(null);
    this.drill.set(null);
    try {
      const result = await this.session.get<Indicators>(
        `/api/communities/${this.communityId()}/financial-indicators`,
      );
      if (current !== this.request) return;
      this.data.set(result);
      this.state.set('ready');
    } catch (error) {
      if (current !== this.request) return;
      this.state.set(
        error instanceof HttpErrorResponse && error.status === 404 ? 'missing' : 'failed',
      );
    }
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
