/// <reference types="@angular/localize" />
import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow } from './shared/table-view';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';

interface BudgetEntry {
  start: string;
  end: string;
  version: number;
  approved: boolean;
  effectiveFrom: string;
  reserveRate: string | null;
}
interface BudgetLine {
  id: string;
  name: string;
  amount: string;
}
interface NamedOption {
  id: string;
  name: string;
}
interface RuleOption extends NamedOption {
  expenseCategoryId: string | null;
}
interface Amounts {
  ordinary: string;
  reserve: string;
  total: string;
  reservePercent: string;
}
interface Preview {
  dueDate: string;
  reserveRate: string | null;
  collectionAccount: NamedOption;
  reserveAccount: NamedOption | null;
  totals: Amounts;
  properties: { propertyId: string; propertyName: string; amounts: Amounts }[];
  excluded: { propertyId: string; propertyName: string }[];
}

@Component({
  selector: 'app-dues-preview',
  imports: [ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './dues-preview.html',
})
export class DuesPreview implements OnInit {
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly entries = signal<BudgetEntry[]>([]);
  protected readonly accounts = signal<NamedOption[]>([]);
  protected readonly rules = signal<RuleOption[]>([]);
  protected readonly lines = signal<BudgetLine[]>([]);
  protected readonly selected = signal<BudgetEntry | null>(null);
  protected readonly result = signal<Preview | null>(null);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly choices = signal<Record<string, string>>({});
  protected readonly form = new FormGroup({
    dueDate: new FormControl('', { nonNullable: true, validators: Validators.required }),
    collectionAccountId: new FormControl('', {
      nonNullable: true,
      validators: Validators.required,
    }),
    reserveAccountId: new FormControl('', { nonNullable: true }),
  });

  private get base() {
    return `/api/communities/${this.communityId()}`;
  }

  constructor() {
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.result.set(null);
      this.message.set('');
    });
  }

  ngOnInit() {
    void this.load();
  }

  private async options<T>(path: string): Promise<T[]> {
    const rows: T[] = [];
    for (let page = 1; !this.destroy.destroyed; page++) {
      const window = await this.session.get<PageWindow<T>>(
        `${this.base}/${path}?window=true&pageSize=100&page=${page}`,
      );
      rows.push(...window.items);
      if (!window.hasNext) break;
    }
    return rows;
  }

  protected async load() {
    this.loading.set(true);
    this.message.set('');
    try {
      const [entries, accounts, rules] = await Promise.all([
        this.session.get<BudgetEntry[]>(this.base + '/budgets'),
        this.options<NamedOption>('bank-accounts'),
        this.options<RuleOption>('allocation-rules'),
      ]);
      if (this.destroy.destroyed) return;
      this.entries.set(entries.filter((entry) => entry.approved));
      this.accounts.set(accounts);
      this.rules.set(rules);
    } catch {
      this.message.set($localize`No s’han pogut carregar les dades de quotes.`);
    } finally {
      this.loading.set(false);
    }
  }

  protected applicableRules(id: string) {
    return this.rules().filter(
      (rule) => rule.expenseCategoryId === null || rule.expenseCategoryId === id,
    );
  }

  protected async selectBudget(key: string) {
    this.selected.set(null);
    this.lines.set([]);
    this.result.set(null);
    this.message.set('');
    const entry = this.entries().find((row) => `${row.start}/${row.version}` === key);
    if (!entry || this.busy()) return;
    this.busy.set(true);
    try {
      const budget = await this.session.get<{ lines: BudgetLine[] }>(`${this.base}/budgets/${key}`);
      if (this.destroy.destroyed) return;
      const lines = budget.lines.filter((line) => line.amount !== '0.00');
      this.choices.set(
        Object.fromEntries(
          lines.map((line) => {
            const eligible = this.applicableRules(line.id);
            const dedicated = eligible.filter((rule) => rule.expenseCategoryId === line.id);
            return [
              line.id,
              dedicated.length === 1
                ? dedicated[0].id
                : eligible.length === 1
                  ? eligible[0].id
                  : '',
            ];
          }),
        ),
      );
      this.form.controls.reserveAccountId.reset();
      this.selected.set(entry);
      this.lines.set(lines);
    } catch {
      this.message.set($localize`No s’ha pogut obrir el pressupost.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected chooseRule(categoryId: string, ruleId: string) {
    this.choices.update((rows) => ({ ...rows, [categoryId]: ruleId }));
    this.result.set(null);
    this.message.set('');
  }

  protected async calculate() {
    const budget = this.selected();
    if (this.busy() || !budget) return;
    const { dueDate, collectionAccountId, reserveAccountId } = this.form.getRawValue();
    if (this.form.invalid) {
      this.message.set($localize`Indica el venciment i el compte de cobrament.`);
      return;
    }
    const rules = this.lines().map((line) => ({
      categoryId: line.id,
      ruleId: this.choices()[line.id],
    }));
    if (rules.some((rule) => !rule.ruleId)) {
      this.message.set($localize`Tria una regla de repartiment per a cada partida.`);
      return;
    }
    this.busy.set(true);
    this.result.set(null);
    this.message.set('');
    try {
      const result = await this.session.post<Preview>(this.base + '/dues/preview', {
        budgetStart: budget.start,
        budgetVersion: budget.version,
        dueDate,
        collectionAccountId,
        rules,
        reserveAccountId: budget.reserveRate === null ? null : reserveAccountId || null,
      });
      if (!this.destroy.destroyed) this.result.set(result);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s’han pogut calcular les quotes.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected euros(amount: string) {
    return amount.replace('.', ',') + ' €';
  }
}
