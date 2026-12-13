import { Component, computed, inject, input, LOCALE_ID, output, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChartColumn, lucideArrowRight } from '@ng-icons/lucide';
import { UI_IMPORTS } from './shared/ui-imports';
import { cashFlow, money, Overview } from './finance-overview';
@Component({
  selector: 'app-cash-flow-chart',
  imports: [NgIcon, ...UI_IMPORTS],
  providers: [provideIcons({ lucideArrowRight, lucideChartColumn })],
  templateUrl: './cash-flow-chart.html',
  styleUrl: './cash-flow-chart.css',
})
export class CashFlowChart {
  readonly data = input.required<Overview>();
  readonly statements = output<void>();
  private readonly locale = inject(LOCALE_ID);
  protected readonly money = money;
  protected readonly range = signal(6);
  protected readonly selected = signal('');
  protected readonly flow = computed(() => {
    return cashFlow(this.data(), this.range());
  });
  protected readonly focusMonth = computed(() =>
    this.flow().months.find((m) => m.key === this.selected()),
  );
  protected readonly month = new Intl.DateTimeFormat(this.locale, {
    month: 'short',
    timeZone: 'UTC',
  });
  protected readonly full = new Intl.DateTimeFormat(this.locale, {
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  });
}
