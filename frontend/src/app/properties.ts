/// <reference types="@angular/localize" />
import { DestroyRef } from '@angular/core';
import { AppNavigation, NavigationState } from './app-navigation';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEye, lucidePencil, lucidePlus } from '@ng-icons/lucide';
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { PropertyDetail } from './property-details';
import { Ownerships } from './ownerships';
import { LIST_IMPORTS } from './shared/list-controls';
import { TableView, PageWindow } from './shared/table-view';
import { ZardCheckboxComponent } from './shared/checkbox';
import { UI_IMPORTS } from './shared/ui-imports';

interface PropertyDetails {
  id: string;
  name: string;
  kind: string;
  version: number;
  isArchived?: boolean;
}

@Component({
  viewProviders: [provideIcons({ lucideEye, lucidePencil, lucidePlus })],
  selector: 'app-properties',
  imports: [
    ZardCheckboxComponent,
    NgIcon,
    ReactiveFormsModule,
    Ownerships,
    PropertyDetail,
    ...LIST_IMPORTS,
    ...UI_IMPORTS,
  ],
  templateUrl: './properties.html',
})
export class Properties {
  protected readonly table = new TableView('name', false);
  protected readonly sortOptions = [
    { value: 'name', label: $localize`Nom` },
    { value: 'kind', label: $localize`Tipus` },
  ];
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly canEdit = input(false);
  private readonly session = inject(SessionService);
  private readonly history = inject(AppNavigation, { optional: true });
  private routeRequest = 0;
  private mutation = 0;
  protected readonly properties = signal<PropertyDetails[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly page = signal(1);
  protected readonly detailProperty = signal<PropertyDetails | null>(null);
  protected readonly ownershipProperty = signal<PropertyDetails | null>(null);
  protected readonly editorOpen = signal(false);
  private requestVersion = 0;
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected appliedSearch = '';
  private editingVersion = 1;
  private editingFromDetails = false;
  protected readonly editingId = signal<string | null>(null);
  protected readonly editingArchived = signal(false);
  protected readonly includeArchived = signal(false);
  protected readonly archiveFilter = new FormControl(false, { nonNullable: true });
  protected readonly archiveReason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.maxLength(1000)],
  });
  protected readonly archivedLabel = $localize`Arxivada`;
  protected readonly residentialLabel = $localize`Habitatge`;
  protected readonly commercialLabel = $localize`Local`;
  protected readonly editLabel = $localize`Edita la finca`;
  protected readonly createLabel = $localize`Afegeix una finca`;
  protected readonly form = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
    kind: new FormControl('Residential', { nonNullable: true }),
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      ++this.routeRequest;
      ++this.mutation;
    });
    effect(() => {
      const id = this.communityId();
      untracked(() => {
        this.page.set(1);
        this.search.reset();
        this.appliedSearch = '';
        this.reset();
        void this.load(id);
      });
    });
    effect(() => {
      const route = this.history?.state();
      const community = this.communityId();
      const canEdit = this.canEdit();
      untracked(() => {
        if (route) void this.restoreView(route, community, canEdit);
      });
    });
  }

  private async restoreView(
    route: NavigationState,
    community: string,
    canEdit: boolean,
  ): Promise<void> {
    const request = ++this.routeRequest;
    if (route.section !== 'properties' || route.community !== community) return;
    if (!canEdit || route.view === 'list') {
      if (this.editorOpen() || this.detailProperty() || this.ownershipProperty()) this.reset();
      return;
    }
    if (route.view === 'create') {
      if (!this.editorOpen() || this.editingId()) this.create();
      return;
    }
    if (route.view === 'review') {
      this.history?.section('settings', community, true);
      return;
    }
    if (route.view === 'coefficient') {
      this.history?.detail('details', route.record, true);
      return;
    }
    if (!['edit', 'details', 'ownerships'].includes(route.view) || !route.record) {
      this.history?.detail('list', '', true);
      return;
    }
    if (route.view === 'edit' && this.editingId() === route.record) return;
    if (route.view === 'details' && this.detailProperty()?.id === route.record) return;
    if (route.view === 'ownerships' && this.ownershipProperty()?.id === route.record) return;
    try {
      const row =
        this.properties().find((item) => item.id === route.record) ??
        (await this.session.get<PropertyDetails>(
          `/api/communities/${community}/properties/${encodeURIComponent(route.record)}`,
        ));
      if (request !== this.routeRequest || community !== this.communityId()) return;
      if (route.view === 'edit') this.edit(row);
      else if (route.view === 'details') this.showDetails(row);
      else this.showOwnerships(row);
    } catch {
      if (request !== this.routeRequest || community !== this.communityId()) return;
      this.reset();
      this.message.set($localize`No s'ha pogut carregar el registre.`);
      this.history?.detail('list', '', true);
    }
  }
  protected backToList(): void {
    this.reset();
    const route = this.history?.state();
    if (
      route?.record &&
      (route.view === 'ownerships' || (route.view === 'edit' && this.editingFromDetails))
    )
      this.history?.up('details', route.record);
    else this.history?.up();
  }

  private async load(communityId: string, page = 1): Promise<void> {
    const requestVersion = ++this.requestVersion;
    this.loading.set(true);
    this.properties.set([]);
    try {
      const rows = await this.session.get<PageWindow<PropertyDetails> | PropertyDetails[]>(
        '/api/communities/' +
          communityId +
          '/properties/?page=' +
          page +
          '&pageSize=' +
          this.table.preferences.tablePageSize() +
          this.table.query() +
          '&search=' +
          encodeURIComponent(this.appliedSearch) +
          '&includeArchived=' +
          this.includeArchived(),
      );
      if (
        requestVersion === this.requestVersion &&
        communityId === this.communityId() &&
        page === this.page()
      )
        this.properties.set(this.table.read(rows));
    } catch {
      if (
        requestVersion === this.requestVersion &&
        communityId === this.communityId() &&
        page === this.page()
      )
        this.message.set($localize`No s'han pogut carregar les finques.`);
    } finally {
      if (
        requestVersion === this.requestVersion &&
        communityId === this.communityId() &&
        page === this.page()
      )
        this.loading.set(false);
    }
  }

  protected applySearch(): void {
    this.appliedSearch = this.search.value.trim();
    this.page.set(1);
    this.reset();
    this.message.set('');
    void this.load(this.communityId());
  }

  protected sortTable(column: string, descending?: boolean): void {
    if (descending === undefined) this.table.sort(column);
    else {
      this.table.sortBy.set(column);
      this.table.descending.set(descending);
    }
    this.page.set(1);
    this.reload();
  }
  protected tableSize(size: number): void {
    this.table.preferences.setTablePageSize(size);
    this.page.set(1);
    this.reload();
  }
  protected tablePage(page: number): void {
    this.changePage(page - this.page());
  }

  protected changePage(delta: number): void {
    this.page.update((page) => Math.max(1, page + delta));
    this.reset();
    void this.load(this.communityId(), this.page());
  }

  protected reload(): void {
    this.reset();
    this.message.set('');
    void this.load(this.communityId(), this.page());
  }

  protected showDetails(property: PropertyDetails): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.detailProperty.set(property);
    this.history?.detail('details', property.id);
  }

  protected showOwnerships(property: PropertyDetails): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.ownershipProperty.set(property);
    this.history?.detail('ownerships', property.id);
  }

  protected create(): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.message.set('');
    this.editorOpen.set(true);
    this.history?.detail('create');
  }

  protected toggleIncludeArchived(value: boolean): void {
    this.includeArchived.set(value);
    this.page.set(1);
    this.reload();
  }

  protected edit(property: PropertyDetails): void {
    ++this.mutation;
    this.editingFromDetails = this.detailProperty()?.id === property.id;
    this.reset();
    this.editorOpen.set(true);
    this.editingId.set(property.id);
    this.editingArchived.set(property.isArchived ?? false);
    this.history?.detail('edit', property.id);
    this.editingVersion = property.version;
    this.form.setValue({ name: property.name, kind: property.kind });
    this.message.set('');
  }

  protected reset(): void {
    ++this.mutation;
    this.busy.set(false);
    this.ownershipProperty.set(null);
    this.detailProperty.set(null);
    this.editorOpen.set(false);
    this.editingId.set(null);
    this.editingArchived.set(false);
    this.archiveReason.reset('');
    this.form.reset({ name: '', kind: 'Residential' });
  }

  protected async setArchived(archived: boolean): Promise<void> {
    const id = this.editingId();
    if (this.busy() || !id || !this.canEdit() || this.archiveReason.invalid) return;
    this.busy.set(true);
    this.message.set('');
    const communityId = this.communityId();
    const operation = ++this.mutation;
    try {
      await this.session.post(
        `/api/communities/${communityId}/properties/${id}/${archived ? 'archive' : 'restore'}`,
        { version: this.editingVersion, reason: this.archiveReason.value.trim() },
      );
      if (operation !== this.mutation || communityId !== this.communityId()) return;
      this.reset();
      this.history?.up();
      const completion = this.mutation;
      await this.load(communityId, this.page());
      if (completion !== this.mutation || communityId !== this.communityId()) return;
      this.message.set(archived ? $localize`Finca arxivada.` : $localize`Finca restaurada.`);
    } catch (error) {
      if (operation !== this.mutation || communityId !== this.communityId()) return;
      this.message.set(
        apiErrorMessage(error, $localize`No s'ha pogut canviar l'estat d'arxiu de la finca.`),
      );
    } finally {
      if (operation === this.mutation) this.busy.set(false);
    }
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid || !this.canEdit() || !this.editorOpen()) return;
    this.busy.set(true);
    this.message.set('');
    const communityId = this.communityId();
    const operation = ++this.mutation;
    const id = this.editingId();
    try {
      await this.session.post(
        '/api/communities/' + communityId + '/properties/' + (id ?? ''),
        { ...this.form.getRawValue(), version: id ? this.editingVersion : 1 },
        id ? 'PUT' : 'POST',
      );
      if (operation !== this.mutation || communityId !== this.communityId()) return;
      this.reset();
      if (id && this.editingFromDetails) this.history?.up('details', id);
      else this.history?.up();
      const completion = this.mutation;
      await this.load(communityId, this.page());
      if (completion !== this.mutation || communityId !== this.communityId()) return;
      this.message.set($localize`Finca desada.`);
    } catch (error) {
      if (operation !== this.mutation || communityId !== this.communityId()) return;
      this.message.set(
        apiErrorMessage(
          error,
          $localize`No s'ha pogut desar la finca. Revisa les dades i els permisos.`,
        ),
      );
    } finally {
      if (operation === this.mutation) this.busy.set(false);
    }
  }
}
