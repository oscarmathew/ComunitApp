/// <reference types="@angular/localize" />
import { CategoryCatalog } from './category-catalog';
import { DestroyRef } from '@angular/core';
import { AppNavigation, NavigationState } from './app-navigation';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideHistory, lucidePencil } from '@ng-icons/lucide';
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
import { communityClock } from './shared/community-clock';
import { apiErrorMessage } from './api-error';
interface Category {
  id: string;
  name: string;
  description: string | null;
  version: number;
}
interface Revision extends Category {
  reason: string;
  changedByName: string | null;
  changedAt: string;
}
@Component({
  viewProviders: [provideIcons({ lucideHistory, lucidePencil })],
  selector: 'app-expense-categories',
  imports: [CategoryCatalog, NgIcon, ReactiveFormsModule, ...LIST_IMPORTS, ...UI_IMPORTS],
  templateUrl: './expense-categories.html',
})
export class ExpenseCategories {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private routeRequest = 0;
  private readonly locale = inject(LOCALE_ID);
  private request = 0;
  protected appliedSearch = '';
  private editing: Category | null = null;
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly table = new TableView();
  protected readonly page = signal(1);
  protected readonly categories = signal<Category[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly mode = signal<'list' | 'create' | 'edit' | 'history'>('list');
  protected readonly createTitle = $localize`Afegeix una categoria`;
  protected readonly editTitle = $localize`Edita la categoria`;
  protected readonly history = signal<Revision[]>([]);
  protected readonly historyPage = signal(1);
  protected readonly historyNext = signal(false);
  protected readonly historyCategory = signal<Category | null>(null);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected readonly sortOptions = [{ value: 'name', label: $localize`Nom` }];
  protected readonly administratorLabel = $localize`Compte d’administració`;
  protected readonly form = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
    description: new FormControl('', {
      nonNullable: true,
      validators: [Validators.maxLength(1000)],
    }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      ++this.routeRequest;
    });
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        this.mode.set('list');
        this.editing = null;
        this.historyCategory.set(null);
        this.history.set([]);
        this.importing.set(false);
        this.form.reset({ name: '', description: '', reason: '' });
        this.search.reset();
        this.appliedSearch = '';
        this.page.set(1);
        void this.load(community);
      });
    });
    effect(() => {
      const route = this.navigation?.state();
      const community = this.communityId();
      untracked(() => {
        if (route) void this.restoreView(route, community);
      });
    });
  }

  private async restoreView(route: NavigationState, community: string): Promise<void> {
    const request = ++this.routeRequest;
    if (route.section !== 'economy' || route.community !== community) return;
    if (
      !['categories', 'category-create', 'category-edit', 'category-history'].includes(route.view)
    )
      return;
    route = {
      ...route,
      view: route.view === 'categories' ? 'list' : route.view.substring('category-'.length),
    };
    if (route.view === 'list') {
      if (this.mode() !== 'list') this.cancel();
      return;
    }
    if (route.view === 'create') {
      if (this.mode() !== 'create') this.create();
      return;
    }
    if (!['edit', 'history'].includes(route.view) || !route.record) {
      this.navigation?.detail('categories', '', true);
      return;
    }
    if (route.view === 'edit' && this.mode() === 'edit' && this.editing?.id === route.record)
      return;
    if (
      route.view === 'history' &&
      this.mode() === 'history' &&
      this.historyCategory()?.id === route.record
    )
      return;
    try {
      const row =
        this.categories().find((item) => item.id === route.record) ??
        (await this.session.get<Category>(
          this.path(community) + '/' + encodeURIComponent(route.record),
        ));
      if (request !== this.routeRequest || community !== this.communityId()) return;
      if (route.view === 'edit') this.edit(row);
      else this.showHistory(row);
    } catch {
      if (request === this.routeRequest) this.navigation?.detail('categories', '', true);
    }
  }

  private path(community = this.communityId()) {
    return `/api/communities/${community}/expense-categories`;
  }
  private async load(community = this.communityId()) {
    const request = ++this.request;
    this.loading.set(true);
    this.categories.set([]);
    this.message.set('');
    try {
      const response = await this.session.get<PageWindow<Category>>(
        `${this.path(community)}?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&sortBy=${this.table.sortBy()}&descending=${this.table.descending()}&search=${encodeURIComponent(this.appliedSearch)}`,
      );
      if (request === this.request && community === this.communityId())
        this.categories.set(this.table.read(response));
    } catch {
      if (request === this.request)
        this.message.set(
          $localize`No s’han pogut carregar les categories de despesa. Torna-ho a provar.`,
        );
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected readonly importing = signal(false);
  protected async imported(result: { created: number; skipped: number }) {
    const community = this.communityId();
    this.importing.set(false);
    this.search.reset();
    this.appliedSearch = '';
    this.page.set(1);
    await this.load();
    if (community === this.communityId() && !this.message())
      this.message.set($localize`Categories creades: ${result.created}. Omeses: ${result.skipped}.`);
  }
  protected applySearch() {
    this.appliedSearch = this.search.value.trim();
    this.page.set(1);
    void this.load();
  }
  protected reload() {
    void this.load();
  }
  protected sortTable(column: string, descending?: boolean) {
    if (descending === undefined) this.table.sort(column);
    else {
      this.table.sortBy.set(column);
      this.table.descending.set(descending);
    }
    this.page.set(1);
    void this.load();
  }
  protected tableSize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.page.set(1);
    void this.load();
  }
  protected tablePage(page: number) {
    this.page.set(page);
    void this.load();
  }
  protected create() {
    if (this.busy()) return;
    ++this.request;
    this.loading.set(false);
    this.editing = null;
    this.form.reset({ name: '', description: '', reason: '' });
    this.message.set('');
    this.mode.set('create');
    this.navigation?.detail('category-create');
  }
  protected edit(category: Category) {
    if (this.busy()) return;
    ++this.request;
    this.loading.set(false);
    this.editing = category;
    this.form.reset({ name: category.name, description: category.description ?? '', reason: '' });
    this.message.set('');
    this.mode.set('edit');
    this.navigation?.detail('category-edit', category.id);
  }
  protected cancel() {
    this.navigation?.up('categories');
    if (this.busy()) return;
    this.mode.set('list');
    this.editing = null;
    this.historyCategory.set(null);
    this.history.set([]);
    this.form.reset({ name: '', description: '', reason: '' });
    void this.load();
  }
  protected get unchanged() {
    return (
      this.editing !== null &&
      this.form.controls.name.value.trim() === this.editing.name &&
      (this.form.controls.description.value.trim() || null) === this.editing.description
    );
  }
  protected get invalid() {
    return (
      this.form.invalid ||
      this.unchanged ||
      !this.form.controls.name.value.trim() ||
      !this.form.controls.reason.value.trim()
    );
  }
  protected async save() {
    if (this.busy() || this.invalid || (this.mode() !== 'create' && this.mode() !== 'edit')) return;
    const community = this.communityId();
    const category = this.editing;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(community) + (category ? `/${category.id}` : ''),
        {
          name: this.form.controls.name.value.trim(),
          description: this.form.controls.description.value.trim() || null,
          reason: this.form.controls.reason.value.trim(),
          version: category?.version ?? 0,
        },
        category ? 'PUT' : 'POST',
      );
      if (community !== this.communityId()) return;
      this.mode.set('list');
      this.navigation?.up('categories');
      this.editing = null;
      this.form.reset({ name: '', description: '', reason: '' });
      await this.load(community);
      if (community === this.communityId())
        this.message.set($localize`Categoria desada amb historial.`);
    } catch (error) {
      if (community === this.communityId())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar la categoria. Revisa les dades i els permisos.`,
          ),
        );
    } finally {
      this.busy.set(false);
    }
  }
  protected showHistory(category: Category) {
    this.historyCategory.set(category);
    this.mode.set('history');
    this.navigation?.detail('category-history', category.id);
    this.historyPage.set(1);
    void this.loadHistory();
  }
  private async loadHistory() {
    const category = this.historyCategory();
    if (!category) return;
    const community = this.communityId();
    const request = ++this.request;
    this.loading.set(true);
    this.history.set([]);
    this.message.set('');
    try {
      const result = await this.session.get<PageWindow<Revision>>(
        `${this.path(community)}/${category.id}/history?page=${this.historyPage()}&pageSize=${this.table.preferences.tablePageSize()}`,
      );
      if (request === this.request && community === this.communityId()) {
        this.history.set(result.items);
        this.historyNext.set(result.hasNext);
      }
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar l’historial de la categoria.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected reloadHistory() {
    void this.loadHistory();
  }
  protected historyResize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.historyPage.set(1);
    void this.loadHistory();
  }
  protected historyGo(page: number) {
    this.historyPage.set(page);
    void this.loadHistory();
  }
  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
}
