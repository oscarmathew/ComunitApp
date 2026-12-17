import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, input, LOCALE_ID, OnInit, output, signal } from '@angular/core';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { formatEuros } from './shared/euros';
import { statementRowError } from './shared/statement-row-errors';
import { UI_IMPORTS } from './shared/ui-imports';

export type IndicatorRowKind = 'movements' | 'pending' | 'errors' | 'duplicates';
export interface IndicatorRow {
  batch: string;
  id: string;
  rowNumber: number;
  date: string | null;
  amount: string | null;
  description: string;
  reference: string | null;
  errors: string[];
}
interface IndicatorRowPage {
  items: IndicatorRow[];
  page: number;
  pageSize: number;
  hasNext: boolean;
}

@Component({
  selector: 'app-indicator-rows',
  imports: [CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './indicator-rows.html',
})
export class IndicatorRows implements OnInit {
  readonly communityId = input.required<string>();
  readonly start = input.required<string>();
  readonly accountId = input.required<string>();
  readonly accountName = input.required<string>();
  readonly kind = input.required<IndicatorRowKind>();
  readonly closed = output<void>();
  readonly movement = output<{ batch: string; row: string }>();
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly data = signal<IndicatorRowPage | null>(null);
  protected readonly failed = signal(false);
  protected readonly unavailable = signal(false);
  protected readonly failure = $localize`No s’han pogut carregar les files.`;
  protected readonly titles: Record<IndicatorRowKind, string> = {
    movements: $localize`Moviments de l’exercici`,
    pending: $localize`Moviments pendents`,
    errors: $localize`Files amb errors`,
    duplicates: $localize`Possibles duplicats`,
  };
  protected readonly error = statementRowError;
  private request = 0;
  private static readonly pageSize = 25;

  ngOnInit() {
    void this.load(1);
  }

  protected async load(page: number) {
    const current = ++this.request;
    this.failed.set(false);
    this.unavailable.set(false);
    this.data.set(null);
    const query = new URLSearchParams({
      account: this.accountId(),
      kind: this.kind(),
      start: this.start(),
      page: String(page),
      pageSize: String(IndicatorRows.pageSize),
    });
    try {
      const result = await this.session.get<IndicatorRowPage>(
        `/api/communities/${this.communityId()}/financial-indicators/rows?${query}`,
      );
      if (current === this.request) this.data.set(result);
    } catch (error) {
      if (current !== this.request) return;
      if (error instanceof HttpErrorResponse && error.status === 404) this.unavailable.set(true);
      else this.failed.set(true);
    }
  }

  protected open(row: IndicatorRow) {
    this.movement.emit({ batch: row.batch, row: row.id });
  }

  protected euros(value: string) {
    return formatEuros(value, this.locale);
  }
}
