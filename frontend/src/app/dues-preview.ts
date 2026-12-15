/// <reference types="@angular/localize" />
import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow } from './shared/table-view';
import { OrdinaryChanges } from './ordinary-changes';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import {
  Amounts,
  DueMonth,
  DueMonthDetails,
  DueMonthEntry,
  DueMonthReview,
  DuePayerChoice,
  PropertyDue,
} from './due-month';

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
interface Settings {
  revision: number;
  collectionAccountId: string | null;
  reserveAccountId: string | null;
  rules: { categoryId: string; ruleId: string }[];
}
interface SimulationInput extends Omit<Settings, 'revision'> {
  budgetStart: string;
  budgetVersion: number;
  dueDate: string;
}
interface Preview {
  dueDate: string;
  reserveRate: string | null;
  collectionAccount: NamedOption;
  reserveAccount: NamedOption | null;
  totals: Amounts;
  properties: PropertyDue[];
  excluded: { propertyId: string; propertyName: string }[];
}

@Component({
  selector: 'app-dues-preview',
  imports: [OrdinaryChanges, ReactiveFormsModule, CivilDatePipe, DueMonth, ...UI_IMPORTS],
  templateUrl: './dues-preview.html',
})
export class DuesPreview implements OnInit {
  readonly timeZone = input('UTC');
  readonly communityId = input.required<string>();
  protected readonly manageReceipt = signal<string | null>(null);
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly entries = signal<BudgetEntry[]>([]);
  protected readonly accounts = signal<NamedOption[]>([]);
  protected readonly rules = signal<RuleOption[]>([]);
  protected readonly lines = signal<BudgetLine[]>([]);
  protected readonly selected = signal<BudgetEntry | null>(null);
  protected readonly result = signal<Preview | null>(null);
  protected readonly settings = signal<Settings | null>(null);
  protected readonly simulated = signal<SimulationInput | null>(null);
  protected readonly months = signal<DueMonthEntry[]>([]);
  protected readonly review = signal<DueMonthReview | null>(null);
  protected readonly detail = signal<DueMonthDetails | null>(null);
  protected readonly status = signal('');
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
      this.simulated.set(null);
      this.review.set(null);
      this.status.set('');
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
      const [entries, accounts, rules, months] = await Promise.all([
        this.session.get<BudgetEntry[]>(this.base + '/budgets'),
        this.options<NamedOption>('bank-accounts'),
        this.options<RuleOption>('allocation-rules'),
        this.session.get<DueMonthEntry[]>(this.base + '/dues/months'),
      ]);
      if (this.destroy.destroyed) return;
      this.entries.set(entries.filter((entry) => entry.approved));
      this.accounts.set(accounts);
      this.rules.set(rules);
      this.months.set(months);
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
    this.settings.set(null);
    this.form.reset();
    this.lines.set([]);
    this.result.set(null);
    this.simulated.set(null);
    this.message.set('');
    const entry = this.entries().find((row) => `${row.start}/${row.version}` === key);
    if (!entry || this.busy()) return;
    this.busy.set(true);
    try {
      const [budget, settings] = await Promise.all([
        this.session.get<{ lines: BudgetLine[] }>(`${this.base}/budgets/${key}`),
        this.session.get<Settings>(`${this.base}/dues/settings/${key}`),
      ]);
      if (this.destroy.destroyed) return;
      const lines = budget.lines.filter((line) => line.amount !== '0.00');
      this.settings.set(settings);
      const saved = new Map(settings.rules.map((row) => [row.categoryId, row.ruleId]));
      this.choices.set(
        Object.fromEntries(
          lines.map((line) => {
            const eligible = this.applicableRules(line.id);
            if (settings.revision) {
              const rule = eligible.find((row) => row.id === saved.get(line.id));
              return [line.id, rule?.id ?? ''];
            }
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
      this.form.patchValue({
        collectionAccountId: settings.collectionAccountId ?? '',
        reserveAccountId: settings.reserveAccountId ?? '',
      });
      this.selected.set(entry);
      this.lines.set(lines);
    } catch {
      this.message.set($localize`No s’ha pogut obrir el pressupost.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected chooseRule(categoryId: string, ruleId: string) {
    this.review.set(null);
    this.choices.update((rows) => ({ ...rows, [categoryId]: ruleId }));
    this.result.set(null);
    this.simulated.set(null);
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
    this.review.set(null);
    this.detail.set(null);
    this.result.set(null);
    this.simulated.set(null);
    this.message.set('');
    try {
      const input = {
        budgetStart: budget.start,
        budgetVersion: budget.version,
        dueDate,
        collectionAccountId,
        rules,
        reserveAccountId: budget.reserveRate === null ? null : reserveAccountId || null,
      };
      const result = await this.session.post<Preview>(this.base + '/dues/preview', input);
      if (!this.destroy.destroyed) {
        this.simulated.set(input);
        this.result.set(result);
      }
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s’han pogut calcular les quotes.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected matchesSaved() {
    const saved = this.settings();
    const input = this.simulated();
    return (
      saved &&
      input &&
      saved.collectionAccountId === input.collectionAccountId &&
      saved.reserveAccountId === input.reserveAccountId &&
      saved.rules.length === input.rules.length &&
      input.rules.every((row) =>
        saved.rules.some(
          (item) => item.categoryId === row.categoryId && item.ruleId === row.ruleId,
        ),
      )
    );
  }

  protected async saveSettings() {
    const preview = this.simulated();
    const saved = this.settings();
    if (this.busy() || !preview || !saved || this.matchesSaved()) return;
    this.busy.set(true);
    this.message.set('');
    try {
      const revision = await this.session.post<number>(this.base + '/dues/settings', {
        expectedRevision: saved.revision,
        preview,
      });
      if (!this.destroy.destroyed)
        this.settings.set({
          revision,
          collectionAccountId: preview.collectionAccountId,
          reserveAccountId: preview.reserveAccountId,
          rules: preview.rules,
        });
    } catch (error) {
      this.message.set(
        apiErrorMessage(error, $localize`No s’ha pogut desar la configuració de quotes.`),
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected recordedMonth() {
    const input = this.simulated();
    return (
      input && this.months().find((row) => row.dueDate.slice(0, 7) === input.dueDate.slice(0, 7))
    );
  }

  protected async reviewMonth() {
    const input = this.simulated();
    if (this.busy() || !this.matchesSaved() || !input) return;
    const { budgetStart, budgetVersion, dueDate } = input;
    this.busy.set(true);
    this.message.set('');
    this.status.set('');
    try {
      const review = await this.session.post<DueMonthReview>(this.base + '/dues/months/review', {
        budgetStart,
        budgetVersion,
        dueDate,
      });
      if (!this.destroy.destroyed) {
        this.detail.set(null);
        this.review.set(review);
      }
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s’ha pogut preparar la consolidació.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected async confirmMonth(payers: DuePayerChoice[]) {
    const input = this.simulated();
    const review = this.review();
    if (this.busy() || !input || !review) return;
    const { budgetStart, budgetVersion, dueDate } = input;
    this.busy.set(true);
    this.message.set('');
    try {
      const id = await this.session.post<string>(this.base + '/dues/months', {
        month: { budgetStart, budgetVersion, dueDate },
        reviewToken: review.reviewToken,
        payers,
      });
      if (this.destroy.destroyed) return;
      this.review.set(null);
      this.result.set(null);
      this.simulated.set(null);
      this.status.set($localize`Quotes del mes consolidades.`);
      const detail = await this.session.get<DueMonthDetails>(this.base + '/dues/months/' + id);
      if (!this.destroy.destroyed) {
        this.detail.set(detail);
        this.months.update((rows) =>
          [detail.entry, ...rows.filter((row) => row.id !== id)].sort((a, b) =>
            b.dueDate.localeCompare(a.dueDate),
          ),
        );
      }
    } catch (error) {
      const fallback = this.review()
        ? $localize`No s’han pogut consolidar les quotes.`
        : $localize`No s’ha pogut carregar el detall. Recarrega la pàgina per consultar-lo.`;
      this.message.set(apiErrorMessage(error, fallback));
    } finally {
      this.busy.set(false);
    }
  }

  protected async issueReceipts(id: string) {
    if (this.busy() || this.detail()?.entry.id !== id) return;
    this.busy.set(true);
    this.message.set('');
    this.status.set('');
    try {
      const detail = await this.session.post<DueMonthDetails>(
        this.base + '/dues/months/' + id + '/receipts',
        {},
      );
      if (!this.destroy.destroyed) this.detail.set(detail);
    } catch (error) {
      this.message.set(
        apiErrorMessage(error, $localize`No s’han pogut emetre els rebuts ordinaris.`),
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected async openMonth(id: string) {
    if (this.busy()) return;
    this.detail.set(null);
    this.review.set(null);
    if (!id) return;
    this.busy.set(true);
    this.message.set('');
    this.status.set('');
    try {
      const detail = await this.session.get<DueMonthDetails>(this.base + '/dues/months/' + id);
      if (!this.destroy.destroyed) this.detail.set(detail);
    } catch {
      this.message.set($localize`No s’ha pogut carregar el venciment consolidat.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected euros(amount: string) {
    return amount.replace('.', ',') + ' €';
  }
}
