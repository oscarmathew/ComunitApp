/// <reference types="@angular/localize" />
import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { LIST_IMPORTS } from './shared/list-controls';
import { TableView, PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';
import { SessionService } from './session.service';

interface PersonOwnershipDetails {
  id: string;
  propertyId: string;
  propertyName: string;
  propertyKind: string;
  validFrom: string;
  validTo: string | null;
  isSuperseded: boolean;
}

@Component({
  selector: 'app-person-properties',
  imports: [ReactiveFormsModule, CivilDatePipe, ...LIST_IMPORTS, ...UI_IMPORTS],
  templateUrl: './person-properties.html',
})
export class PersonProperties {
  protected readonly table = new TableView('name', false);
  protected readonly sortOptions = [
    { value: 'name', label: $localize`Finca` },
    { value: 'kind', label: $localize`Tipus` },
    { value: 'validFrom', label: $localize`Des de` },
    { value: 'validTo', label: $localize`Fins a (inclòs)` },
    { value: 'status', label: $localize`Registre` },
  ];
  readonly communityId = input.required<string>();
  readonly personId = input.required<string>();
  readonly personName = input.required<string>();
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  private request = 0;
  private appliedSearch = '';
  protected readonly rows = signal<PersonOwnershipDetails[]>([]);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly message = signal('');
  protected readonly residentialLabel = $localize`Habitatge`;
  protected readonly commercialLabel = $localize`Local`;
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });

  constructor() {
    effect(() => {
      const community = this.communityId();
      const person = this.personId();
      untracked(() => {
        this.page.set(1);
        this.appliedSearch = '';
        this.search.reset();
        this.message.set('');
        void this.load(community, person);
      });
    });
  }

  private async load(community = this.communityId(), person = this.personId()): Promise<void> {
    const request = ++this.request;
    this.loading.set(true);
    this.rows.set([]);
    this.message.set('');
    try {
      const rows = await this.session.get<
        PageWindow<PersonOwnershipDetails> | PersonOwnershipDetails[]
      >(
        `/api/communities/${community}/people/${person}/ownerships?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}${this.table.query()}&search=${encodeURIComponent(this.appliedSearch)}`,
      );
      if (
        request === this.request &&
        community === this.communityId() &&
        person === this.personId()
      )
        this.rows.set(this.table.read(rows));
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’han pogut carregar les finques d’aquesta persona.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  protected applySearch(): void {
    this.appliedSearch = this.search.value.trim();
    this.page.set(1);
    void this.load();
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
    void this.load();
  }
  protected reload(): void {
    void this.load();
  }
}
