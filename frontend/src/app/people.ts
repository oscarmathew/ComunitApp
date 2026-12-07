/// <reference types="@angular/localize" />
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideHouse, lucidePencil } from '@ng-icons/lucide';
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { PersonProperties } from './person-properties';
import { LIST_IMPORTS } from './shared/list-controls';
import { TableView, PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';

interface PersonDetails {
  id: string;
  name: string;
  email: string | null;
  version: number;
}

@Component({
  viewProviders: [provideIcons({ lucideHouse, lucidePencil })],
  selector: 'app-people',
  imports: [NgIcon, ReactiveFormsModule, PersonProperties, ...LIST_IMPORTS, ...UI_IMPORTS],
  templateUrl: './people.html',
})
export class People {
  protected readonly table = new TableView('name', false);
  protected readonly sortOptions = [
    { value: 'name', label: $localize`Nom` },
    { value: 'email', label: $localize`Correu electrònic` },
  ];
  readonly communityId = input.required<string>();
  readonly canEdit = input(false);
  private readonly session = inject(SessionService);
  protected readonly people = signal<PersonDetails[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly page = signal(1);
  protected readonly selectedPerson = signal<PersonDetails | null>(null);
  protected readonly editorOpen = signal(false);
  private requestVersion = 0;
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected appliedSearch = '';
  private editingVersion = 1;
  protected readonly editingId = signal<string | null>(null);
  protected readonly noEmailLabel = $localize`Sense correu`;
  protected readonly editLabel = $localize`Edita la persona`;
  protected readonly createLabel = $localize`Afegeix una persona`;
  protected readonly form = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(200)],
    }),
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.email, Validators.maxLength(256)],
    }),
  });

  constructor() {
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
  }

  private async load(communityId: string, page = 1): Promise<void> {
    const requestVersion = ++this.requestVersion;
    this.loading.set(true);
    this.people.set([]);
    try {
      const rows = await this.session.get<PageWindow<PersonDetails> | PersonDetails[]>(
        '/api/communities/' +
          communityId +
          '/people/?page=' +
          page +
          '&pageSize=' +
          this.table.preferences.tablePageSize() +
          this.table.query() +
          '&search=' +
          encodeURIComponent(this.appliedSearch),
      );
      if (
        requestVersion === this.requestVersion &&
        communityId === this.communityId() &&
        page === this.page()
      )
        this.people.set(this.table.read(rows));
    } catch {
      if (
        requestVersion === this.requestVersion &&
        communityId === this.communityId() &&
        page === this.page()
      )
        this.message.set($localize`No s'han pogut carregar les persones.`);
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

  protected showProperties(person: PersonDetails): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.selectedPerson.set(person);
  }

  protected create(): void {
    if (!this.canEdit() || this.busy()) return;
    this.reset();
    this.message.set('');
    this.editorOpen.set(true);
  }

  protected edit(person: PersonDetails): void {
    this.editorOpen.set(true);
    this.editingId.set(person.id);
    this.editingVersion = person.version;
    this.form.setValue({ name: person.name, email: person.email ?? '' });
    this.message.set('');
  }

  protected reset(): void {
    this.selectedPerson.set(null);
    this.editorOpen.set(false);
    this.editingId.set(null);
    this.form.reset({ name: '', email: '' });
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid || !this.canEdit() || !this.editorOpen()) return;
    this.busy.set(true);
    this.message.set('');
    const communityId = this.communityId();
    const id = this.editingId();
    try {
      await this.session.post(
        '/api/communities/' + communityId + '/people/' + (id ?? ''),
        { ...this.form.getRawValue(), version: id ? this.editingVersion : 1 },
        id ? 'PUT' : 'POST',
      );
      this.reset();
      await this.load(communityId, this.page());
      this.message.set($localize`Persona desada.`);
    } catch (error) {
      this.message.set(
        apiErrorMessage(
          error,
          $localize`No s'ha pogut desar la persona. Revisa les dades i els permisos.`,
        ),
      );
    } finally {
      this.busy.set(false);
    }
  }
}
