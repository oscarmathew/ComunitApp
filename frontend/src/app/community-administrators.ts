/// <reference types="@angular/localize" />
import {
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideShield } from '@ng-icons/lucide';
import { AppNavigation } from './app-navigation';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
interface Member {
  personId: string;
  personName: string;
  email: string | null;
  enabled: boolean;
  administrator: boolean;
  version: number;
}
@Component({
  selector: 'app-community-administrators',
  imports: [NgIcon, ReactiveFormsModule, ...UI_IMPORTS, ...LIST_IMPORTS],
  viewProviders: [provideIcons({ lucideShield })],
  templateUrl: './community-administrators.html',
})
export class CommunityAdministrators {
  readonly communityId = input.required<string>();
  readonly closed = output<void>();
  readonly changed = output<void>();
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  protected readonly rows = signal<Member[]>([]);
  protected readonly selected = signal<Member | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly table = new TableView();
  protected readonly page = signal(1);
  protected readonly options = [{ value: 'name', label: $localize`Persona` }];
  protected readonly searchForm = new FormGroup({
    search: new FormControl('', { nonNullable: true }),
  });
  protected readonly form = new FormGroup({
    role: new FormControl('member', { nonNullable: true }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });
  private request = 0;
  private operation = 0;
  private appliedSearch = '';
  private context = '';
  private person = '';
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.request++;
      this.operation++;
    });
    effect(() => {
      const community = this.communityId(),
        route = this.navigation?.state();
      untracked(() => {
        const person =
          route?.section === 'communities' && route.view === 'administrators' ? route.panel : '';
        if (this.context === community && this.person === person) return;
        if (this.context !== community) {
          this.page.set(1);
          this.appliedSearch = '';
          this.searchForm.reset();
          this.rows.set([]);
        }
        this.context = community;
        this.person = person;
        this.operation++;
        this.busy.set(false);
        this.selected.set(null);
        void this.reload();
      });
    });
  }
  private base() {
    return '/api/platform/communities/' + this.communityId() + '/administrators';
  }
  protected async reload() {
    const request = ++this.request;
    this.loading.set(true);
    this.message.set('');
    try {
      if (this.person) {
        const item = await this.session.get<Member>(this.base() + '/' + this.person);
        if (request !== this.request) return;
        this.selected.set(item);
        this.form.reset({ role: item.administrator ? 'administrator' : 'member', reason: '' });
      } else {
        const data = await this.session.get<PageWindow<Member>>(
          this.base() +
            `?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&sortBy=name&descending=${this.table.descending()}&search=${encodeURIComponent(this.appliedSearch)}`,
        );
        if (request === this.request) this.rows.set(this.table.read(data));
      }
    } catch (error) {
      if (request === this.request)
        this.message.set(
          apiErrorMessage(error, $localize`No s’han pogut carregar els rols de la comunitat.`),
        );
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected edit(member: Member) {
    if (this.navigation) this.navigation.panel(member.personId);
    else {
      this.person = member.personId;
      this.selected.set(member);
      this.form.reset({ role: member.administrator ? 'administrator' : 'member', reason: '' });
    }
  }
  protected back() {
    this.operation++;
    this.busy.set(false);
    if (this.navigation) this.navigation.panel('');
    else {
      this.person = '';
      this.selected.set(null);
      void this.reload();
    }
  }
  protected filter() {
    this.appliedSearch = this.searchForm.controls.search.value.trim();
    this.page.set(1);
    void this.reload();
  }
  protected sort(descending: boolean) {
    this.table.descending.set(descending);
    this.page.set(1);
    void this.reload();
  }
  protected pageTo(page: number) {
    this.page.set(page);
    void this.reload();
  }
  protected resize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.page.set(1);
    void this.reload();
  }
  protected async save() {
    const member = this.selected();
    if (!member || this.form.invalid || this.busy()) return;
    const operation = ++this.operation;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.base() + '/' + member.personId,
        {
          version: member.version,
          administrator: this.form.controls.role.value === 'administrator',
          reason: this.form.controls.reason.value,
        },
        'PUT',
      );
      if (operation === this.operation) {
        this.changed.emit();
        this.back();
      }
    } catch (error) {
      if (operation === this.operation)
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut canviar el rol. Recarrega les dades: no es pot retirar l’últim administrador actiu ni nomenar un usuari desactivat.`,
          ),
        );
    } finally {
      if (operation === this.operation) this.busy.set(false);
    }
  }
}
