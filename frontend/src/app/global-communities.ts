/// <reference types="@angular/localize" />
import { CategoryCatalog } from './category-catalog';
import { CommunityAdministrators } from './community-administrators';
import { AppNavigation } from './app-navigation';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowRight, lucideShield } from '@ng-icons/lucide';
import { Component, effect, inject, output, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { CommunityForm } from './community-form';
import { CommunitySummary, SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
@Component({
  viewProviders: [provideIcons({ lucideArrowRight, lucideShield })],
  selector: 'app-global-communities',
  imports: [
    CategoryCatalog,
    CommunityAdministrators,
    NgIcon,
    ReactiveFormsModule,
    CommunityForm,
    ...LIST_IMPORTS,
    ...UI_IMPORTS,
  ],
  templateUrl: './global-communities.html',
})
export class GlobalCommunities {
  readonly opened = output<CommunitySummary>();
  readonly changed = output<void>();
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private request = 0;
  private appliedSearch = '';
  protected readonly table = new TableView();
  protected readonly rows = signal<CommunitySummary[]>([]);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly creating = signal(false);
  protected readonly administrators = signal<CommunitySummary | null>(null);
  private roleRequest = 0;
  protected readonly message = signal('');
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected readonly sortOptions = [{ value: 'name', label: $localize`Nom` }];
  constructor() {
    void this.load();
    effect(() => {
      const route = this.navigation?.state();
      untracked(() => {
        if (!route || route.section !== 'communities') return;
        if (route.view === 'administrators' && route.record) {
          if (this.administrators()?.id !== route.record)
            void this.openAdministratorsById(route.record);
        } else {
          this.roleRequest++;
          this.administrators.set(null);
        }
        if (route.view === 'create' && !this.creating()) this.create();
        else if (route.view !== 'create' && this.creating()) this.cancel();
      });
    });
  }
  protected manageAdministrators(row: CommunitySummary) {
    this.roleRequest++;
    this.administrators.set(row);
    this.navigation?.detail('administrators', row.id);
  }
  private async openAdministratorsById(id: string) {
    const request = ++this.roleRequest;
    this.administrators.set(null);
    try {
      const row = await this.session.get<CommunitySummary>('/api/communities/' + id);
      if (request === this.roleRequest) this.administrators.set(row);
    } catch {
      if (request === this.roleRequest)
        this.message.set($localize`No s’ha pogut carregar la comunitat.`);
    }
  }
  protected closeAdministrators() {
    this.roleRequest++;
    this.administrators.set(null);
    this.navigation?.up();
    void this.load();
  }
  private async load() {
    const request = ++this.request;
    this.loading.set(true);
    this.rows.set([]);
    this.message.set('');
    try {
      const result = await this.session.get<PageWindow<CommunitySummary>>(
        `/api/session/communities?window=true&page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&sortBy=name&descending=${this.table.descending()}&search=${encodeURIComponent(this.appliedSearch)}`,
      );
      if (request === this.request) this.rows.set(this.table.read(result));
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar el catàleg de comunitats.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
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
    this.createdId.set('');
    ++this.request;
    this.loading.set(false);
    this.message.set('');
    this.creating.set(true);
    this.navigation?.detail('create');
  }
  protected cancel() {
    this.navigation?.up();
    this.creating.set(false);
    void this.load();
  }
  protected readonly catalog = signal(false);
  protected readonly createdId = signal('');
  protected finishImport(result: { created: number; skipped: number }) {
    this.catalog.set(false);
    this.message.set($localize`Categories creades: ${result.created}. Omeses: ${result.skipped}.`);
  }
  protected async openCreated() {
    const id = this.createdId();
    if (!id) return;
    try {
      const community = await this.session.get<CommunitySummary>('/api/communities/' + id);
      this.createdId.set('');
      this.opened.emit(community);
    } catch {
      this.message.set($localize`No s’ha pogut carregar la comunitat.`);
    }
  }
  protected saved(id: string) {
    this.createdId.set(id);
    this.navigation?.up();
    this.creating.set(false);
    this.changed.emit();
    this.page.set(1);
    this.appliedSearch = '';
    this.search.reset();
    void this.load();
  }
}
