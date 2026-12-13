import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePrinter } from '@ng-icons/lucide';
import { assemblyBudget, BudgetSnapshot, PriorBudget } from './assembly-budget';
import { Period } from './budget-execution';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';
import { BudgetImpact } from './budget-impact';
import { SessionService } from './session.service';

@Component({
  selector: 'app-budget-report',
  imports: [BudgetImpact, CivilDatePipe, NgIcon, ...UI_IMPORTS],
  providers: [provideIcons({ lucidePrinter })],
  templateUrl: './budget-report.html',
  styleUrl: './budget-report.css',
})
export class BudgetReport implements OnInit {
  readonly communityId = input.required<string>();
  readonly communityName = input.required<string>();
  readonly current = input.required<BudgetSnapshot>();
  readonly previous = input.required<Period | undefined>();
  readonly today = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly report = signal<ReturnType<typeof assemblyBudget> | null>(null);
  protected readonly showImpact = signal(false);
  protected readonly failed = signal(false);
  protected readonly colors = ['#2563eb', '#047857', '#be185d', '#7c3aed', '#0e7490', '#b45309'];
  protected rate(value: string) {
    const [whole, fraction = ''] = value.split('.');
    const decimals = fraction.replace(/0+$/, '');
    return decimals ? whole + ',' + decimals : whole;
  }
  private readonly whole = new Intl.NumberFormat('ca');
  protected cutoff: string | null = null;

  ngOnInit() {
    void this.load();
  }

  protected async load() {
    this.failed.set(false);
    const prior = this.previous();
    const base = '/api/communities/' + this.communityId();
    try {
      let comparison: PriorBudget | null = null;
      if (prior) {
        const today = this.today();
        this.cutoff = today < prior.start ? null : today < prior.end ? today : prior.end;
        const [snapshot, spending] = await Promise.all([
          this.session.get<BudgetSnapshot>(base + '/budgets/' + prior.start + '/' + prior.version),
          this.cutoff
            ? this.session.get<{ categories: PriorBudget['actuals'] }>(
                base + '/expense-report?from=' + prior.start + '&to=' + this.cutoff + '&pageSize=1',
              )
            : null,
        ]);
        if (this.destroy.destroyed) return;
        comparison = { ...snapshot, cutoff: this.cutoff, actuals: spending?.categories ?? [] };
      }
      this.report.set(assemblyBudget(this.current(), comparison));
    } catch {
      if (!this.destroy.destroyed) this.failed.set(true);
    }
  }

  protected money(value: bigint | null, signed = false) {
    if (value === null) return '—';
    const amount = value < 0n ? -value : value;
    const sign = value < 0n ? '−' : signed && value > 0n ? '+' : '';
    return (
      sign + this.whole.format(amount / 100n) + ',' + String(amount % 100n).padStart(2, '0') + ' €'
    );
  }

  protected print() {
    if (this.report()) window.print();
  }
}
