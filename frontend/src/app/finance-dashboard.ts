import { CashFlowChart } from './cash-flow-chart';
import { Component, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowUpRight,
  lucideLandmark,
  lucideReceiptText,
  lucideRefreshCw,
  lucideWallet,
  lucideChartPie,
  lucideArrowRight,
} from '@ng-icons/lucide';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';
import { money, overview, Overview } from './finance-overview';
import { FinancialIndicators } from './financial-indicators';

@Component({
  selector: 'app-finance-dashboard',
  imports: [CashFlowChart, FinancialIndicators, NgIcon, CivilDatePipe, ...UI_IMPORTS],
  providers: [
    provideIcons({
      lucideArrowUpRight,
      lucideLandmark,
      lucideReceiptText,
      lucideRefreshCw,
      lucideWallet,
      lucideChartPie,
      lucideArrowRight,
    }),
  ],
  templateUrl: './finance-dashboard.html',
  styleUrl: './finance-dashboard.css',
})
export class FinanceDashboard implements OnInit {
  readonly communityId = input.required<string>();
  readonly timeZone = input<string>();
  readonly navigate = output<
    'treasury' | 'outstanding' | 'list' | 'imports' | 'budget' | 'expense-report' | 'accounts'
  >();
  readonly movement = output<{ batch: string; row: string }>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly data = signal<ReturnType<typeof overview> | null>(null);
  protected readonly failed = signal(false);
  protected readonly loading = signal(false);
  protected readonly colors = ['#2563eb', '#0d9488', '#8b5cf6', '#d97706', '#db5777', '#64748b'];
  protected readonly money = money;
  ngOnInit() {
    void this.load();
  }
  protected async load() {
    if (this.loading()) return;
    this.failed.set(false);
    this.loading.set(true);
    this.data.set(null);
    try {
      const data = await this.session.get<Overview>(
        '/api/communities/' + this.communityId() + '/finance-dashboard',
      );
      if (!this.destroy.destroyed) this.data.set(overview(data));
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }
}
