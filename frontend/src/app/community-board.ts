/// <reference types="@angular/localize" />
import {
  Component,
  DestroyRef,
  LOCALE_ID,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideEye,
  lucideUserPlus,
  lucideTrash2,
  lucideCheck,
  lucidePencil,
} from '@ng-icons/lucide';
import { AppNavigation } from './app-navigation';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
interface Seat {
  roleId: string;
  name: string;
  isPresident: boolean;
  personId: string | null;
  personName: string | null;
}
interface Board {
  id: string;
  version: number;
  confirmed: boolean;
  effectiveOn: string;
  at: string;
  reason: string;
  actorUserId: string;
  seats: Seat[];
}
interface State {
  version: number;
  today: string;
  current: Board | null;
  draft: Board | null;
}
interface History {
  id: string;
  version: number;
  confirmed: boolean;
  effectiveOn: string;
  at: string;
  reason: string;
}
interface Person {
  id: string;
  name: string;
}
const presidentId = 'b0a00000-0000-4000-8000-000000000001';
@Component({
  selector: 'app-community-board',
  imports: [CivilDatePipe, NgIcon, ReactiveFormsModule, ...UI_IMPORTS, ...LIST_IMPORTS],
  viewProviders: [
    provideIcons({ lucideEye, lucideUserPlus, lucideTrash2, lucideCheck, lucidePencil }),
  ],
  templateUrl: './community-board.html',
})
export class CommunityBoard {
  protected readonly addRoleTitle = $localize`Afegeix un càrrec`;
  protected readonly renameRoleTitle = $localize`Edita el nom del càrrec`;
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly state = signal<State | null>(null);
  protected readonly detail = signal<Board | null>(null);
  protected readonly roles = signal<Seat[]>([]);
  protected readonly mode = signal('');
  protected readonly history = signal<History[]>([]);
  protected readonly people = signal<Person[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly table = new TableView();
  protected readonly page = signal(1);
  protected readonly hasNextPeople = signal(false);
  protected readonly options = [{ value: 'name', label: $localize`Càrrec` }];
  protected readonly form = new FormGroup({
    effectiveOn: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });
  protected readonly roleForm = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
  });
  protected readonly searchForm = new FormGroup({
    search: new FormControl('', { nonNullable: true }),
  });
  protected readonly editing = computed(() => this.mode().startsWith('edit'));
  protected readonly renaming = computed(() => this.mode().startsWith('edit-role:'));
  protected readonly selecting = computed(() => this.mode().startsWith('edit-person:'));
  protected readonly selectedRole = computed(() =>
    this.roles().find((x) => x.roleId === this.mode().slice('edit-person:'.length)),
  );
  protected readonly displayedSeats = computed(() =>
    this.mode().startsWith('revision:')
      ? (this.detail()?.seats ?? [])
      : this.editing()
        ? this.roles()
        : (this.state()?.current?.seats ?? []),
  );
  protected readonly visibleSeats = computed(() =>
    this.displayedSeats().slice(
      (this.page() - 1) * this.table.preferences.tablePageSize(),
      this.page() * this.table.preferences.tablePageSize(),
    ),
  );
  protected readonly hasNextSeats = computed(
    () => this.page() * this.table.preferences.tablePageSize() < this.displayedSeats().length,
  );
  protected readonly presidentAssigned = computed(() =>
    this.roles().some((x) => x.isPresident && !!x.personId),
  );
  private request = 0;
  private operation = 0;
  private context = '';
  private appliedSearch = '';
  private version = 0;
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.request++;
      this.operation++;
    });
    effect(() => {
      const community = this.communityId(),
        route = this.navigation?.state();
      untracked(() => {
        const mode = route?.section === 'settings' && route.view === 'board' ? route.panel : '';
        if (this.context === community && this.mode() === mode) return;
        const preserve = this.context === community && this.editing() && mode.startsWith('edit');
        if (this.context !== community) {
          this.state.set(null);
          this.history.set([]);
          this.people.set([]);
        }
        this.context = community;
        this.mode.set(mode);
        this.page.set(1);
        this.request++;
        this.operation++;
        this.busy.set(false);
        this.message.set('');
        this.detail.set(null);
        if (!preserve) {
          this.roles.set([]);
          this.form.reset();
          this.roleForm.reset();
          this.searchForm.reset();
          this.appliedSearch = '';
          void this.reload();
        } else if (this.selecting()) {
          this.appliedSearch = '';
          this.searchForm.reset();
          void this.loadPeople();
        }
      });
    });
  }
  private base() {
    return '/api/communities/' + this.communityId() + '/board';
  }
  protected go(mode: string) {
    if (mode === 'edit-role') this.roleForm.reset();
    if (this.navigation) this.navigation.panel(mode);
    else {
      const preserve = this.editing() && mode.startsWith('edit');
      this.mode.set(mode);
      this.page.set(1);
      this.operation++;
      this.request++;
      this.message.set('');
      if (!preserve) void this.reload();
      else if (this.selecting()) void this.loadPeople();
    }
  }
  protected async reload() {
    const request = ++this.request;
    this.loading.set(true);
    this.message.set('');
    try {
      const state = await this.session.get<State>(this.base());
      if (request !== this.request) return;
      this.state.set(state);
      if (this.editing()) {
        this.version = state.version;
        const source = state.draft ?? state.current;
        this.roles.set(
          source
            ? source.seats.map((x) => ({ ...x }))
            : [
                {
                  roleId: presidentId,
                  name: 'President',
                  isPresident: true,
                  personId: null,
                  personName: null,
                },
              ],
        );
        this.form.reset({ effectiveOn: state.draft?.effectiveOn ?? state.today, reason: '' });
        if (this.renaming())
          this.roleForm.reset({
            name:
              this.roles().find((x) => x.roleId === this.mode().slice('edit-role:'.length))?.name ??
              '',
          });
        if (this.selecting()) {
          await this.loadPeople();
          return;
        }
      } else if (this.mode() === 'history') {
        const data = await this.session.get<PageWindow<History>>(
          this.base() +
            `/history?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}`,
        );
        if (request === this.request) this.history.set(this.table.read(data));
      } else if (this.mode().startsWith('revision:')) {
        const detail = await this.session.get<Board>(
          this.base() + '/history/' + this.mode().slice(9),
        );
        if (request === this.request) this.detail.set(detail);
      }
    } catch (error) {
      if (request === this.request)
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut carregar la junta.`));
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected rename(role: Seat) {
    if (role.isPresident) return;
    this.roleForm.reset({ name: role.name });
    this.go('edit-role:' + role.roleId);
  }
  protected addRole() {
    const name = this.roleForm.controls.name.value.trim();
    const roleId = this.renaming() ? this.mode().slice('edit-role:'.length) : '';
    if (this.roleForm.invalid || (!roleId && this.roles().length >= 100)) return;
    if (
      this.roles().some((x) => x.roleId !== roleId && x.name.toUpperCase() === name.toUpperCase())
    ) {
      this.message.set($localize`Ja existeix un càrrec amb aquest nom.`);
      return;
    }
    if (roleId)
      this.roles.update((rows) =>
        rows.map((x) => (x.roleId === roleId && !x.isPresident ? { ...x, name } : x)),
      );
    else
      this.roles.update((rows) => [
        ...rows,
        { roleId: crypto.randomUUID(), name, isPresident: false, personId: null, personName: null },
      ]);
    this.roleForm.reset();
    this.go('edit');
  }
  protected remove(role: Seat) {
    if (!role.isPresident)
      this.roles.update((rows) => rows.filter((x) => x.roleId !== role.roleId));
  }
  protected choose(person: Person | null) {
    const role = this.selectedRole();
    if (!role) return;
    this.roles.update((rows) =>
      rows.map((x) =>
        x.roleId === role.roleId
          ? { ...x, personId: person?.id ?? null, personName: person?.name ?? null }
          : x,
      ),
    );
    this.go('edit');
  }
  protected searchPeople() {
    this.appliedSearch = this.searchForm.controls.search.value.trim();
    this.page.set(1);
    void this.loadPeople();
  }
  private async loadPeople() {
    const request = ++this.request;
    this.loading.set(true);
    this.people.set([]);
    try {
      const data = await this.session.get<PageWindow<Person>>(
        `/api/communities/${this.communityId()}/people?window=true&page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&search=${encodeURIComponent(this.appliedSearch)}`,
      );
      if (request === this.request) {
        this.people.set(data.items);
        this.hasNextPeople.set(data.hasNext);
      }
    } catch (error) {
      if (request === this.request)
        this.message.set(apiErrorMessage(error, $localize`No s’han pogut carregar les persones.`));
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected pageTo(page: number) {
    this.page.set(page);
    if (this.selecting()) void this.loadPeople();
    else if (this.mode() === 'history') void this.reload();
  }
  protected resize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.pageTo(1);
  }
  protected async save(confirm: boolean) {
    if (this.form.invalid || this.busy() || (confirm && !this.presidentAssigned())) return;
    const operation = ++this.operation;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(this.base(), {
        version: this.version,
        confirm,
        effectiveOn: this.form.controls.effectiveOn.value,
        reason: this.form.controls.reason.value,
        seats: this.roles().map((x) => ({ roleId: x.roleId, name: x.name, personId: x.personId })),
      });
      if (operation === this.operation) this.go('');
    } catch (error) {
      if (operation === this.operation)
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar la junta. Revisa les persones, la data i si un altre administrador ha fet canvis.`,
          ),
        );
    } finally {
      if (operation === this.operation) this.busy.set(false);
    }
  }
  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
}
