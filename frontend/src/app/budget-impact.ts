import { Component, computed, DestroyRef, inject, input, signal } from '@angular/core';
import { apiErrorMessage } from './api-error';
import type { BudgetPart } from './budget-composition';
import { cents } from './budget-execution';
import type { Amounts, PropertyDue } from './due-month';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import type { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';

interface Rule {
  id: string;
  name: string;
  expenseCategoryId: string | null;
}

interface Impact {
  periodStart: string;
  previousDate: string | null;
  previousTotals: Record<string, string>;
  projection: {
    totals: Amounts;
    properties: PropertyDue[];
    excluded: { propertyId: string; propertyName: string }[];
  };
}

@Component({
  selector: 'app-budget-impact',
  imports: [CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './budget-impact.html',
})
export class BudgetImpact {
  readonly communityId = input.required<string>();
  readonly start = input.required<string>();
  readonly parts = input.required<BudgetPart[]>();
  readonly rate = input.required<string | null>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly base = computed(() => '/api/communities/' + this.communityId());
  protected readonly lines = computed(() =>
    this.parts()
      .map(({ id, name, amount }) => ({ id, name, amount: amount.replace(',', '.') }))
      .filter((line) => cents(line.amount) > 0n),
  );
  protected readonly options = signal<Rule[] | null>(null);
  protected readonly choices = signal<Record<string, string>>({});
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly impact = signal<Impact | null>(null);
  protected readonly rows = computed(() => {
    const data = this.impact();
    if (!data) return [];
    const included = new Set(data.projection.properties.map((row) => row.propertyId));
    const excluded = data.projection.excluded
      .filter((row) => !included.has(row.propertyId))
      .map((row) => ({
        ...row,
        amounts: { ordinary: '0', reserve: '0', total: '0', reservePercent: '0' },
      }));
    return [...data.projection.properties, ...excluded].map((row) => {
      const previous = data.previousTotals[row.propertyId];
      const delta = previous == null ? null : cents(row.amounts.total) - cents(previous);
      return { ...row, previous, delta, excluded: !included.has(row.propertyId) };
    });
  });
  protected eligible(id: string) {
    return (
      this.options()?.filter(
        (rule) => rule.expenseCategoryId === null || rule.expenseCategoryId === id,
      ) ?? []
    );
  }
  protected choose(id: string, value: string) {
    this.choices.update((old) => ({ ...old, [id]: value }));
    this.impact.set(null);
    this.error.set('');
  }
  protected async open() {
    this.busy.set(true);
    this.error.set('');
    try {
      const rules: Rule[] = [];
      for (let page = 1; ; page++) {
        const result = await this.session.get<PageWindow<Rule>>(
          this.base() + '/allocation-rules?window=true&pageSize=100&page=' + page,
        );
        if (this.destroy.destroyed) return;
        rules.push(...result.items);
        if (!result.hasNext) break;
      }
      this.options.set(rules);
      for (const line of this.lines()) {
        const eligible = this.eligible(line.id);
        const dedicated = eligible.filter((rule) => rule.expenseCategoryId === line.id);
        const preferred = dedicated.length === 1 ? dedicated : eligible;
        if (preferred.length === 1) this.choose(line.id, preferred[0].id);
      }
    } catch {
      this.error.set($localize`No s’han pogut carregar les regles de repartiment.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected async simulate() {
    if (this.busy()) return;
    const rules = this.lines().map((line) => ({
      categoryId: line.id,
      ruleId: this.choices()[line.id],
    }));
    if (rules.some((rule) => !rule.ruleId)) {
      this.error.set($localize`Tria una regla per a cada partida amb import positiu.`);
      return;
    }
    this.busy.set(true);
    this.error.set('');
    this.impact.set(null);
    try {
      this.impact.set(
        await this.session.post<Impact>(this.base() + '/dues/draft-impact', {
          start: this.start(),
          reserveRate: this.rate()?.replace(',', '.') ?? null,
          lines: this.lines().map(({ id, amount }) => ({ id, amount })),
          rules,
        }),
      );
    } catch (error) {
      this.error.set(apiErrorMessage(error, $localize`No s’han pogut calcular les quotes.`));
    } finally {
      this.busy.set(false);
    }
  }
  protected money(value: string | bigint | undefined) {
    if (value === undefined) return '—';
    const amount = typeof value === 'bigint' ? value : cents(value);
    const abs = amount < 0n ? -amount : amount;
    const sign = amount < 0n ? '−' : typeof value === 'bigint' && amount > 0n ? '+' : '';
    return (
      sign + (abs / 100n).toLocaleString('ca') + ',' + String(abs % 100n).padStart(2, '0') + ' €'
    );
  }
}
