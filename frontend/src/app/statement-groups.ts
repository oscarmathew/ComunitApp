import { Component, computed, inject, input, signal, OnInit, DestroyRef } from '@angular/core';
import { ReactiveFormsModule, FormControl } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown, lucideRefreshCw, lucideArrowUpRight } from '@ng-icons/lucide';
import { SessionService } from './session.service';
import { AppNavigation } from './app-navigation';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow } from './shared/table-view';
import { ZardCheckboxComponent } from './shared/checkbox';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { money } from './finance-overview';
import { cents } from './budget-execution';

interface Choice {
  id: string;
  name: string;
}
export interface Candidate {
  id: string;
  batchId: string;
  version: number;
  date: string;
  description: string;
  emitter: string | null;
  amount: string;
  hint: string | null;
  guidance: string | null;
  canGroup: boolean;
  possibleMatch: boolean;
}
interface Group {
  key: string;
  first: Candidate;
  rows: Candidate[];
  total: bigint;
  eligible: Candidate[];
}
function amount(row: Candidate) {
  return row.amount.startsWith('-') ? -cents(row.amount.slice(1)) : cents(row.amount);
}
export function groupRows(rows: Candidate[]) {
  const groups = new Map<string, Group>();
  for (const row of rows) {
    const key = JSON.stringify([
      row.emitter,
      row.description,
      row.hint,
      row.guidance,
      row.amount.startsWith('-'),
    ]);
    const group: Group = groups.get(key) ?? { key, first: row, rows: [], total: 0n, eligible: [] };
    group.rows.push(row);
    group.total += amount(row);
    if (row.canGroup) group.eligible.push(row);
    groups.set(key, group);
  }
  return [...groups.values()].sort(
    (a, b) => b.eligible.length - a.eligible.length || b.rows.length - a.rows.length,
  );
}

@Component({
  selector: 'app-statement-groups',
  imports: [...UI_IMPORTS, ReactiveFormsModule, CivilDatePipe, ZardCheckboxComponent, NgIcon],
  providers: [provideIcons({ lucideChevronDown, lucideRefreshCw, lucideArrowUpRight })],
  templateUrl: './statement-groups.html',
})
export class StatementGroups implements OnInit {
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly navigation = inject(AppNavigation);
  protected readonly money = money;
  protected readonly amount = amount;
  protected readonly accounts = signal<Choice[]>([]);
  protected readonly account = new FormControl('', { nonNullable: true });
  protected readonly categories = signal<Choice[]>([]);
  protected readonly category = signal('');
  protected readonly page = signal<PageWindow<Candidate> | null>(null);
  protected readonly groups = computed(() => groupRows(this.page()?.items ?? []));
  protected readonly filter = signal('');
  protected readonly filtered = computed(() =>
    this.groups().filter((g) =>
      [g.first.description, g.first.emitter, g.first.hint].some((v) =>
        v?.toLowerCase().includes(this.filter().toLowerCase().trim()),
      ),
    ),
  );
  protected readonly active = signal<Group | null>(null);
  protected readonly selected = signal<Candidate[]>([]);
  protected readonly total = computed(() => -this.selected().reduce((s, r) => s + amount(r), 0n));
  protected readonly missingHint = computed(() => {
    const hint = this.active()?.first.hint;
    return hint && !this.categories().some((c) => c.name.toLowerCase() === hint.toLowerCase())
      ? hint
      : null;
  });
  protected readonly categoryName = computed(
    () => this.categories().find((c) => c.id === this.category())?.name,
  );
  protected readonly confirming = signal(false);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly message = signal('');
  protected readonly error = signal('');
  protected readonly modalError = signal('');
  protected readonly suggestion = signal('');
  protected readonly openLabel = $localize`Obre el moviment del` + ' ';
  protected readonly space = ' · ';
  protected readonly title = $localize`Confirma les despeses`;
  protected checks = new Map<Candidate, FormControl<boolean>>();
  private generation = 0;
  private requestId = '';
  private get base() {
    return '/api/communities/' + this.communityId();
  }
  private get endpoint() {
    return this.base + '/bank-accounts/' + this.account.value + '/statement-groups';
  }

  async ngOnInit() {
    await this.load();
  }
  private async choices(path: string) {
    const items: Choice[] = [];
    for (let page = 1; !this.destroy.destroyed; page++) {
      const data = await this.session.get<PageWindow<Choice>>(
        this.base + '/' + path + '?window=true&pageSize=100&page=' + page,
      );
      items.push(...data.items);
      if (!data.hasNext) break;
    }
    return items;
  }
  protected async load(page = 1, success = '') {
    if (this.loading() || this.saving()) return;
    this.loading.set(true);
    this.error.set('');
    this.message.set(success);
    this.active.set(null);
    this.selected.set([]);
    this.page.set(null);
    this.filter.set('');
    try {
      const [accounts, categories] = await Promise.all([
        this.choices('bank-accounts'),
        this.choices('expense-categories'),
      ]);
      if (this.destroy.destroyed) return;
      this.accounts.set(accounts);
      this.categories.set(categories);
      if (!accounts.some((a) => a.id === this.account.value))
        this.account.setValue(accounts[0]?.id ?? '');
      if (this.account.value)
        this.page.set(
          await this.session.get<PageWindow<Candidate>>(this.endpoint + '?page=' + page),
        );
    } catch {
      this.error.set($localize`No s’han pogut carregar els grups. Torna-ho a provar.`);
    } finally {
      this.loading.set(false);
    }
  }
  protected async open(group: Group) {
    if (this.saving()) return;
    this.error.set('');
    this.message.set('');
    this.category.set('');
    this.suggestion.set('');
    this.selected.set([]);
    this.active.set(this.active() === group ? null : group);
    const generation = ++this.generation;
    this.checks = new Map(
      group.eligible.map((row) => [row, new FormControl(false, { nonNullable: true })]),
    );
    const row = group.eligible[0];
    if (!row || !this.active()) return;
    const match = this.categories().find((c) => c.name.toLowerCase() === row.hint?.toLowerCase());
    if (match) this.category.set(match.id);
    try {
      const data = await this.session.get<{ categorySuggestion?: Choice & { source: string } }>(
        this.base + '/statements/' + row.batchId + '/rows/' + row.id,
      );
      const suggestion = data.categorySuggestion;
      if (
        generation === this.generation &&
        this.active() === group &&
        suggestion &&
        !this.confirming() &&
        this.category() === (match?.id ?? '')
      ) {
        this.category.set(suggestion.id);
        this.suggestion.set(
          suggestion.source === 'Rule'
            ? $localize`Regla desada`
            : $localize`Historial de la comunitat`,
        );
      }
    } catch {
      /* The administrator can still choose a category manually. */
    }
  }
  protected choose(category: string) {
    this.generation++;
    this.category.set(category);
    this.suggestion.set('');
  }
  protected selectAll(group: Group) {
    const next = this.selected().length ? [] : group.eligible.slice(0, 100);
    this.selected.set(next);
    this.checks.forEach((ctrl, row) => ctrl.setValue(next.includes(row)));
  }
  protected toggle(row: Candidate, checked: boolean) {
    if (!row.canGroup || this.saving() || this.confirming()) return;
    this.selected.update((list) =>
      checked ? [...list, row].slice(0, 100) : list.filter((r) => r.id !== row.id),
    );
  }
  protected async addCategory(label: string) {
    if (this.saving()) return;
    this.saving.set(true);
    this.error.set('');
    try {
      const result = await this.session.post<Choice>(this.base + '/expense-categories', {
        name: label,
        reason: $localize`Categoria creada des de la revisió d’extractes`,
      });
      this.categories.set([...this.categories(), result]);
      this.choose(result.id);
    } catch {
      this.error.set($localize`No s’ha pogut crear la categoria. Actualitza les dades.`);
    } finally {
      this.saving.set(false);
    }
  }
  protected confirm() {
    if (!this.categoryName() || !this.selected().length || this.saving()) return;
    this.requestId = crypto.randomUUID();
    this.modalError.set('');
    this.confirming.set(true);
  }
  protected async save() {
    if (!this.confirming() || this.saving() || !this.selected().length || !this.categoryName())
      return;
    this.saving.set(true);
    this.modalError.set('');
    const total = money(this.total());
    try {
      const count = await this.session.post<number>(this.endpoint, {
        requestId: this.requestId,
        categoryId: this.category(),
        rows: this.selected().map(({ id, version }) => ({ id, version })),
      });
      if (this.destroy.destroyed) return;
      this.confirming.set(false);
      this.saving.set(false);
      await this.load(
        1,
        $localize`Despeses registrades: ${count} · ${total}. Pagaments pendents de conciliació.`,
      );
    } catch {
      this.modalError.set(
        $localize`No s’ha pogut confirmar el resultat. Pots repetir la mateixa sol·licitud o tancar i actualitzar els grups.`,
      );
    } finally {
      this.saving.set(false);
    }
  }
}
