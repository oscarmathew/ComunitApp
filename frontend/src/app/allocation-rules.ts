/// <reference types="@angular/localize" />
import {
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { AppNavigation } from './app-navigation';
import { SessionService } from './session.service';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideHistory, lucidePencil, lucideCalculator } from '@ng-icons/lucide';
import { LIST_IMPORTS } from './shared/list-controls';
import { ZardCheckboxComponent } from './shared/checkbox';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow, TableView } from './shared/table-view';
import { communityClock } from './shared/community-clock';
import { apiErrorMessage } from './api-error';

export interface AllocationRule {
  id: string;
  name: string;
  method: 'Coefficient' | 'Equal';
  expenseCategoryId: string | null;
  participantCount: number;
  version: number;
  effectiveFrom: string;
}
interface RuleDetails {
  id: string;
  name: string;
  method: 'Coefficient' | 'Equal';
  expenseCategoryId: string | null;
  propertyIds: string[];
  version: number;
}
interface RuleRevision {
  id: string;
  version: number;
  name: string;
  method: string;
  propertyIds: string[];
  reason: string;
  changedByName: string | null;
  effectiveFrom: string;
}
interface PropertyOption {
  id: string;
  name: string;
  isArchived: boolean;
}
interface CategoryOption {
  id: string;
  name: string;
}
interface Preview {
  amount: string;
  method: string;
  at: string;
  shares: { propertyId: string; propertyName: string; weight: string; amount: string }[];
  excluded: { propertyId: string; propertyName: string; reason: string }[];
}

@Component({
  selector: 'app-allocation-rules',
  imports: [ReactiveFormsModule, NgIcon, ZardCheckboxComponent, ...LIST_IMPORTS, ...UI_IMPORTS],
  viewProviders: [provideIcons({ lucideHistory, lucidePencil, lucideCalculator })],
  templateUrl: './allocation-rules.html',
})
export class AllocationRules {
  protected readonly createTitle = $localize`Afegeix una regla de repartiment`;
  protected readonly editTitle = $localize`Edita la regla de repartiment`;
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private routeRequest = 0;
  private readonly locale = inject(LOCALE_ID);
  private request = 0;
  private operation = 0;
  protected readonly table = new TableView();
  protected readonly page = signal(1);
  protected readonly historyPage = signal(1);
  protected readonly historyNext = signal(false);
  protected readonly historySize = signal(50);
  protected readonly sortOptions = [{ value: 'name', label: $localize`Nom` }];
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  private appliedSearch = '';
  private current(community: string, operation: number) {
    return community === this.communityId() && operation === this.operation;
  }
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly rules = signal<AllocationRule[]>([]);
  protected readonly properties = signal<PropertyOption[]>([]);
  protected readonly categories = signal<CategoryOption[]>([]);
  protected readonly selected = signal<Set<string>>(new Set());
  protected readonly editing = signal<RuleDetails | null>(null);
  protected readonly history = signal<RuleRevision[]>([]);
  protected readonly preview = signal<Preview | null>(null);
  protected readonly previewRule = signal<AllocationRule | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly mode = signal<'list' | 'form' | 'history' | 'preview'>('list');
  protected readonly activeProperties = computed(() =>
    this.properties().filter((p) => !p.isArchived || this.editing()?.propertyIds.includes(p.id)),
  );
  protected readonly form = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
    method: new FormControl<'Coefficient' | 'Equal'>('Coefficient', { nonNullable: true }),
    expenseCategoryId: new FormControl('', { nonNullable: true }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });
  protected readonly previewForm = new FormGroup({
    amount: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^[0-9]{1,12}(\.[0-9]{1,2})?$/)],
    }),
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      ++this.operation;
      ++this.request;
      ++this.routeRequest;
    });
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        ++this.operation;
        this.rules.set([]);
        this.history.set([]);
        this.properties.set([]);
        this.categories.set([]);
        this.participantControls.clear();
        this.editing.set(null);
        this.selected.set(new Set());
        this.preview.set(null);
        this.previewRule.set(null);
        this.busy.set(false);
        this.page.set(1);
        this.search.reset();
        this.appliedSearch = '';
        this.mode.set('list');
        this.message.set('');
        void this.load(community);
      });
    });
    effect(() => {
      const route = this.navigation?.state();
      const community = this.communityId();
      untracked(() => {
        const request = ++this.routeRequest;
        if (
          !route ||
          route.community !== community ||
          route.section !== 'expenses' ||
          route.view !== 'allocations'
        )
          return;
        void this.restorePanel(route.panel, community, request);
      });
    });
  }

  private async restorePanel(panel: string, community: string, request: number) {
    if (!panel) {
      if (this.mode() !== 'list' || this.busy()) {
        ++this.operation;
        this.busy.set(false);
        this.back();
      }
      return;
    }
    if (panel === 'create') {
      if (this.mode() !== 'form' || this.editing()) await this.create();
      return;
    }
    const [mode, id] = panel.split(':');
    if (!['edit', 'history', 'preview'].includes(mode) || !id) {
      this.navigation?.panel('');
      return;
    }
    if (
      (mode === 'edit' && this.mode() === 'form' && this.editing()?.id === id) ||
      (this.mode() === mode && this.previewRule()?.id === id)
    )
      return;
    try {
      const details = await this.session.get<RuleDetails>(
        `${this.path(community)}/${encodeURIComponent(id)}`,
      );
      if (request !== this.routeRequest || community !== this.communityId()) return;
      const rule: AllocationRule = {
        ...details,
        participantCount: details.propertyIds.length,
        effectiveFrom: '',
      };
      if (mode === 'edit') await this.edit(rule);
      else if (mode === 'history') await this.showHistory(rule);
      else this.openPreview(rule);
    } catch (error) {
      if (request === this.routeRequest && community === this.communityId()) {
        this.navigation?.panel('');
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut carregar la regla.`));
      }
    }
  }

  private path(community = this.communityId()) {
    return `/api/communities/${community}/allocation-rules`;
  }

  protected async load(community = this.communityId()) {
    const request = ++this.request;
    this.loading.set(true);
    try {
      const rules = await this.session.get<PageWindow<AllocationRule> | AllocationRule[]>(
        `${this.path(community)}?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&search=${encodeURIComponent(this.appliedSearch)}${this.table.query()}`,
      );
      if (request === this.request && community === this.communityId())
        this.rules.set(this.table.read(rules));
    } catch (error) {
      if (request === this.request)
        this.message.set(
          apiErrorMessage(error, $localize`No s’han pogut carregar les regles de repartiment.`),
        );
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  private async loadOptions(community: string, operation: number) {
    const properties: PropertyOption[] = [];
    for (let page = 1; page <= 50; page++) {
      const result = await this.session.get<PageWindow<PropertyOption>>(
        `/api/communities/${community}/properties?page=${page}&pageSize=100&window=true&sortBy=name&includeArchived=true`,
      );
      if (!this.current(community, operation)) return;
      properties.push(...result.items);
      if (!result.hasNext) break;
      if (page === 50) throw new Error('allocation.options.limit');
    }
    const categories: CategoryOption[] = [];
    for (let page = 1; page <= 50; page++) {
      const result = await this.session.get<PageWindow<CategoryOption>>(
        `/api/communities/${community}/expense-categories?page=${page}&pageSize=100&window=true`,
      );
      if (!this.current(community, operation)) return;
      categories.push(...result.items);
      if (!result.hasNext) break;
      if (page === 50) throw new Error('allocation.options.limit');
    }
    if (!this.current(community, operation)) return;
    this.properties.set(properties);
    this.categories.set(categories);
  }

  protected async create() {
    await this.openForm(null);
  }

  protected async edit(rule: AllocationRule) {
    await this.openForm(rule);
  }

  private async openForm(summary: AllocationRule | null) {
    const community = this.communityId();
    const operation = ++this.operation;
    this.busy.set(true);
    this.message.set('');
    try {
      const rule = summary
        ? await this.session.get<RuleDetails>(`${this.path(community)}/${summary.id}`)
        : null;
      if (!this.current(community, operation)) return;
      await this.loadOptions(community, operation);
      if (!this.current(community, operation)) return;
      this.editing.set(rule);
      this.participantControls.clear();
      this.selected.set(new Set(rule?.propertyIds ?? this.activeProperties().map((p) => p.id)));
      this.form.reset({
        name: rule?.name ?? '',
        method: rule?.method ?? 'Coefficient',
        expenseCategoryId: rule?.expenseCategoryId ?? '',
        reason: '',
      });
      this.mode.set('form');
      this.navigation?.panel(rule ? `edit:${rule.id}` : 'create');
    } catch (error) {
      if (this.current(community, operation))
        this.message.set(
          apiErrorMessage(error, $localize`No s’han pogut carregar les dades de la regla.`),
        );
    } finally {
      if (this.current(community, operation)) this.busy.set(false);
    }
  }

  private readonly participantControls = new Map<string, FormControl<boolean>>();
  protected participantControl(id: string) {
    let control = this.participantControls.get(id);
    if (!control) {
      control = new FormControl(this.selected().has(id), { nonNullable: true });
      this.participantControls.set(id, control);
    }
    return control;
  }

  protected toggle(id: string, checked: boolean) {
    const next = new Set(this.selected());
    if (checked) next.add(id);
    else next.delete(id);
    this.selected.set(next);
  }

  protected get invalid() {
    return (
      this.form.invalid ||
      !this.form.controls.name.value.trim() ||
      !this.form.controls.reason.value.trim() ||
      this.selected().size === 0 ||
      this.selected().size > 2000
    );
  }

  protected async save() {
    if (this.busy() || this.invalid) return;
    const community = this.communityId();
    const rule = this.editing();
    const operation = ++this.operation;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(community) + (rule ? `/${rule.id}` : ''),
        {
          name: this.form.controls.name.value.trim(),
          method: this.form.controls.method.value,
          expenseCategoryId: this.form.controls.expenseCategoryId.value || null,
          propertyIds: [...this.selected()],
          reason: this.form.controls.reason.value.trim(),
          version: rule?.version ?? 0,
        },
        rule ? 'PUT' : 'POST',
      );
      if (!this.current(community, operation)) return;
      this.mode.set('list');
      this.busy.set(false);
      this.navigation?.panel('');
      this.editing.set(null);
      await this.load(community);
      if (!this.current(community, operation)) return;
      this.message.set($localize`Regla de repartiment desada amb historial.`);
    } catch (error) {
      if (this.current(community, operation))
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar la regla. Revisa les dades i els permisos.`,
          ),
        );
    } finally {
      if (this.current(community, operation)) this.busy.set(false);
    }
  }

  protected async showHistory(rule: AllocationRule, page = 1) {
    const community = this.communityId();
    const operation = ++this.operation;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.loadOptions(community, operation);
      if (!this.current(community, operation)) return;
      const rows = await this.session.get<PageWindow<RuleRevision> | RuleRevision[]>(
        `${this.path(community)}/${rule.id}/history?page=${page}&pageSize=${this.historySize()}&window=true`,
      );
      if (!this.current(community, operation)) return;
      this.history.set(Array.isArray(rows) ? rows : rows.items);
      this.historyPage.set(page);
      this.historyNext.set(Array.isArray(rows) ? rows.length === this.historySize() : rows.hasNext);
      this.previewRule.set(rule);
      this.mode.set('history');
      this.navigation?.panel(`history:${rule.id}`);
    } catch (error) {
      if (this.current(community, operation))
        this.message.set(
          apiErrorMessage(error, $localize`No s’ha pogut carregar l’historial de la regla.`),
        );
    } finally {
      if (this.current(community, operation)) this.busy.set(false);
    }
  }

  protected openPreview(rule: AllocationRule) {
    this.previewRule.set(rule);
    this.preview.set(null);
    this.previewForm.reset({ amount: '' });
    this.message.set('');
    this.mode.set('preview');
    this.navigation?.panel(`preview:${rule.id}`);
  }

  protected async calculate() {
    const rule = this.previewRule();
    if (!rule || this.previewForm.invalid || this.busy()) return;
    const community = this.communityId();
    const operation = ++this.operation;
    this.busy.set(true);
    this.message.set('');
    try {
      const amount = encodeURIComponent(this.previewForm.controls.amount.value);
      const result = await this.session.get<Preview>(
        `${this.path(community)}/${rule.id}/preview?amount=${amount}`,
      );
      if (this.current(community, operation)) this.preview.set(result);
    } catch (error) {
      if (!this.current(community, operation)) return;
      this.preview.set(null);
      this.message.set(apiErrorMessage(error, $localize`No s’ha pogut calcular el repartiment.`));
    } finally {
      if (this.current(community, operation)) this.busy.set(false);
    }
  }

  protected back() {
    if (this.busy()) return;
    ++this.operation;
    this.mode.set('list');
    this.navigation?.panel('');
    this.editing.set(null);
    this.preview.set(null);
  }

  protected sortTable(column: string, descending?: boolean) {
    if (this.loading() || this.busy()) return;
    if (descending === undefined) this.table.sort(column);
    else {
      this.table.sortBy.set(column);
      this.table.descending.set(descending);
    }
    this.page.set(1);
    void this.load();
  }
  protected applySearch() {
    this.appliedSearch = this.search.value.trim();
    this.page.set(1);
    void this.load();
  }
  protected tablePage(page: number) {
    this.page.set(page);
    void this.load();
  }
  protected tableSize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.tablePage(1);
  }
  protected historyResize(size: number) {
    this.historySize.set(size);
    this.historyMove(1);
  }
  protected historyMove(page: number) {
    const rule = this.previewRule();
    if (rule) void this.showHistory(rule, page);
  }

  protected methodLabel(method: string) {
    return method === 'Equal' ? $localize`Parts iguals` : $localize`Coeficient`;
  }

  protected propertyNames(ids: string[]) {
    const names = new Map(this.properties().map((p) => [p.id, p.name]));
    return ids.map((id) => names.get(id) ?? id).join(', ');
  }

  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
}
