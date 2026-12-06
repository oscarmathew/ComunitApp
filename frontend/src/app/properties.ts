/// <reference types="@angular/localize" />
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { Ownerships } from './ownerships';
import { UI_IMPORTS } from './shared/ui-imports';

interface PropertyDetails {
  id: string;
  name: string;
  kind: string;
  version: number;
}

@Component({
  selector: 'app-properties',
  imports: [ReactiveFormsModule, Ownerships, ...UI_IMPORTS],
  templateUrl: './properties.html',
})
export class Properties {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly canEdit = input(false);
  private readonly session = inject(SessionService);
  protected readonly properties = signal<PropertyDetails[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly page = signal(1);
  protected readonly ownershipProperty = signal<PropertyDetails | null>(null);
  protected readonly editorOpen = signal(false);
  private requestVersion = 0;
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected appliedSearch = '';
  private editingVersion = 1;
  protected readonly editingId = signal<string | null>(null);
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
    effect(() => {
      const id = this.communityId();
      this.page.set(1);
      this.search.reset();
      this.appliedSearch = '';
      this.reset();
      void this.load(id);
    });
  }

  private async load(communityId: string, page = 1): Promise<void> {
    const requestVersion = ++this.requestVersion;
    this.loading.set(true);
    this.properties.set([]);
    try {
      const rows = await this.session.get<PropertyDetails[]>(
        '/api/communities/' +
          communityId +
          '/properties/?page=' +
          page +
          '&pageSize=50&search=' +
          encodeURIComponent(this.appliedSearch),
      );
      if (
        requestVersion === this.requestVersion &&
        communityId === this.communityId() &&
        page === this.page()
      )
        this.properties.set(rows);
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

  protected showOwnerships(property: PropertyDetails): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.ownershipProperty.set(property);
  }

  protected create(): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.message.set('');
    this.editorOpen.set(true);
  }

  protected edit(property: PropertyDetails): void {
    this.editorOpen.set(true);
    this.editingId.set(property.id);
    this.editingVersion = property.version;
    this.form.setValue({ name: property.name, kind: property.kind });
    this.message.set('');
  }

  protected reset(): void {
    this.ownershipProperty.set(null);
    this.editorOpen.set(false);
    this.editingId.set(null);
    this.form.reset({ name: '', kind: 'Residential' });
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid || !this.canEdit() || !this.editorOpen()) return;
    this.busy.set(true);
    this.message.set('');
    const communityId = this.communityId();
    const id = this.editingId();
    try {
      await this.session.post(
        '/api/communities/' + communityId + '/properties/' + (id ?? ''),
        { ...this.form.getRawValue(), version: id ? this.editingVersion : 1 },
        id ? 'PUT' : 'POST',
      );
      this.reset();
      await this.load(communityId, this.page());
      this.message.set($localize`Finca desada.`);
    } catch (error) {
      this.message.set(
        apiErrorMessage(
          error,
          $localize`No s'ha pogut desar la finca. Revisa les dades i els permisos.`,
        ),
      );
    } finally {
      this.busy.set(false);
    }
  }
}
