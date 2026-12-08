/// <reference types="@angular/localize" />
import { DestroyRef } from '@angular/core';
import { AppNavigation } from './app-navigation';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideSlidersHorizontal } from '@ng-icons/lucide';
import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
import { PropertyCoefficient } from './property-coefficient';
interface ReviewRow {
  id: string;
  name: string;
  kind: string;
  value: string | null;
}
interface Review {
  model: string;
  policyVersion: number;
  propertyCount: number;
  pendingCount: number;
  total: string;
  status: string;
  properties: PageWindow<ReviewRow>;
}
@Component({
  viewProviders: [provideIcons({ lucideSlidersHorizontal })],
  selector: 'app-coefficient-review',
  imports: [NgIcon, ReactiveFormsModule, PropertyCoefficient, ...LIST_IMPORTS, ...UI_IMPORTS],
  templateUrl: './coefficient-review.html',
})
export class CoefficientReview {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private selectionRequest = 0;
  private request = 0;
  private appliedSearch = '';
  private pendingOnly = false;
  protected readonly table = new TableView();
  protected readonly page = signal(1);
  protected readonly review = signal<Review | null>(null);
  protected readonly selected = signal<ReviewRow | null>(null);
  protected readonly loading = signal(false);
  protected readonly message = signal('');
  protected readonly sortOptions = [
    { value: 'name', label: $localize`Finca` },
    { value: 'kind', label: $localize`Tipus` },
    { value: 'value', label: $localize`Coeficient` },
    { value: 'status', label: $localize`Estat` },
  ];
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly filter = new FormControl('all', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected readonly residential = $localize`Habitatge`;
  protected readonly commercial = $localize`Local`;
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      ++this.selectionRequest;
    });
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        this.selected.set(null);
        this.review.set(null);
        this.page.set(1);
        this.search.reset();
        this.filter.setValue('all');
        this.appliedSearch = '';
        this.pendingOnly = false;
        void this.load(community);
      });
    });
    effect(() => {
      const route = this.navigation?.state();
      const community = this.communityId();
      untracked(() => {
        const request = ++this.selectionRequest;
        if (
          !route ||
          route.section !== 'settings' ||
          route.community !== community ||
          route.view !== 'coefficient-review'
        )
          return;
        if (!route.record) {
          if (this.selected()) this.closeEditor();
          return;
        }
        if (this.selected()?.id === route.record) return;
        void this.session
          .get<ReviewRow>(
            `/api/communities/${community}/properties/${encodeURIComponent(route.record)}`,
          )
          .then((row) => {
            if (request === this.selectionRequest && community === this.communityId())
              this.selected.set(row);
          })
          .catch(() => {
            if (request === this.selectionRequest)
              this.navigation?.detail('coefficient-review', '', true);
          });
      });
    });
  }

  protected display(value: string) {
    return value.replace('.', ',');
  }
  protected statusText(status: string) {
    switch (status) {
      case 'ModelRequired':
        return $localize`Confirma el model a Configuració → Model de coeficients abans d’informar els valors.`;
      case 'NoProperties':
        return $localize`Afegeix finques a la comunitat per poder revisar els coeficients.`;
      case 'MissingValues':
        return $localize`Hi ha finques sense coeficient per a la revisió actual del model.`;
      case 'PercentageTotalInvalid':
        return $localize`Els percentatges de totes les finques han de sumar exactament 100%.`;
      case 'WeightTotalInvalid':
        return $localize`La suma dels pesos ha de ser superior a zero.`;
      default:
        return $localize`Totes les finques tenen valor i el total compleix el criteri del model.`;
    }
  }
  private async load(community = this.communityId()) {
    const request = ++this.request;
    this.loading.set(true);
    this.message.set('');
    try {
      const review = await this.session.get<Review>(
        `/api/communities/${community}/coefficient-review?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&sortBy=${this.table.sortBy()}&descending=${this.table.descending()}&search=${encodeURIComponent(this.appliedSearch)}&pendingOnly=${this.pendingOnly}`,
      );
      if (request === this.request && community === this.communityId()) this.review.set(review);
    } catch {
      if (request === this.request)
        this.message.set(
          $localize`No s’ha pogut carregar la revisió dels coeficients. Torna-ho a provar.`,
        );
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected applySearch() {
    this.appliedSearch = this.search.value.trim();
    this.pendingOnly = this.filter.value === 'pending';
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
  protected edit(row: ReviewRow) {
    this.selected.set(row);
    this.navigation?.detail('coefficient-review', row.id);
  }
  protected closeEditor() {
    this.navigation?.up('coefficient-review');
    this.selected.set(null);
    void this.load();
  }
}
