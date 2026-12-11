/// <reference types="@angular/localize" />
import {
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
  LOCALE_ID,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil, lucideHistory } from '@ng-icons/lucide';
import { AppNavigation } from './app-navigation';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
import { communityClock } from './shared/community-clock';
interface PersonAccess {
  personId: string;
  personName: string;
  contactEmail: string | null;
  userId: string | null;
  loginEmail: string | null;
  isEnabled: boolean;
  isAdministrator: boolean;
  version: number;
  invitationId: string | null;
  invitationExpiresAt: string | null;
  invitationVersion: number | null;
  invitedEmail: string | null;
  isSelf: boolean;
  isArchived?: boolean;
}
interface Audit {
  actorUserId: string | null;
  actorName: string | null;
  action: string;
  source: string;
  version: number;
  at: string;
  reason: string;
  enabled: boolean | null;
  isAdministrator: boolean | null;
}
@Component({
  selector: 'app-community-users',
  imports: [ReactiveFormsModule, NgIcon, ...UI_IMPORTS, ...LIST_IMPORTS],
  viewProviders: [provideIcons({ lucidePencil, lucideHistory })],
  templateUrl: './community-users.html',
})
export class CommunityUsers {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly personId = input<string | null>(null);
  readonly closed = output<void>();
  private readonly session = inject(SessionService);
  private readonly history = inject(AppNavigation, { optional: true });
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly rows = signal<PersonAccess[]>([]);
  protected readonly selected = signal<PersonAccess | null>(null);
  protected readonly audit = signal<Audit[]>([]);
  protected readonly view = signal('list');
  protected readonly record = signal('');
  protected readonly page = signal(1);
  protected readonly table = new TableView();
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly token = signal('');
  protected readonly tokenExpiry = signal('');
  protected readonly options = [{ value: 'name', label: $localize`Persona` }];
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected readonly invite = new FormGroup({
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.email, Validators.maxLength(256)],
    }),
  });
  protected readonly change = new FormGroup({
    status: new FormControl('active', { nonNullable: true }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });
  private request = 0;
  private operation = 0;
  private context = '';
  private routeKey = '';
  private appliedSearch = '';
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.request++;
      this.operation++;
    });
    effect(() => {
      const community = this.communityId(),
        person = this.personId(),
        route = this.history?.state();
      untracked(() => {
        if (community !== this.context) {
          this.context = community;
          this.routeKey = '';
          this.rows.set([]);
          this.selected.set(null);
          this.token.set('');
          this.search.reset();
          this.appliedSearch = '';
        }
        if (person) {
          const embeddedView =
            route?.section === 'people' &&
            route.view === 'access' &&
            route.record === person &&
            route.panel.startsWith('user-')
              ? route.panel.slice(5)
              : 'edit';
          this.apply(
            ['edit', 'invite', 'history'].includes(embeddedView) ? embeddedView : 'edit',
            person,
          );
        } else if (!route) this.apply('list', '');
        else if (route.section === 'users' && route.community === community)
          this.apply(route.view, route.record);
      });
    });
  }
  private base() {
    return '/api/communities/' + this.communityId();
  }
  private key() {
    return this.communityId() + '|' + this.view() + '|' + this.record();
  }
  protected go(view: string, person = '') {
    if (this.personId()) {
      if (this.history) this.history.panel(view === 'edit' ? '' : 'user-' + view);
      else this.apply(view, person || this.personId()!);
    } else if (this.history) this.history.detail(view, person);
    else this.apply(view, person);
  }
  protected back() {
    const embedded = this.personId();
    if (embedded) {
      if (this.view() === 'edit') this.closed.emit();
      else this.go('edit', embedded);
    } else if (this.history) this.history.up();
    else this.apply('list', '');
  }
  private apply(view: string, person: string) {
    if (!['list', 'edit', 'invite', 'history'].includes(view)) {
      this.go('list');
      return;
    }
    const key = this.communityId() + '|' + view + '|' + person;
    if (key === this.routeKey) return;
    this.routeKey = key;
    this.view.set(view);
    this.record.set(person);
    this.page.set(1);
    this.message.set('');
    this.token.set('');
    this.selected.set(null);
    this.busy.set(false);
    this.request++;
    this.operation++;
    void this.reload();
  }
  protected async reload() {
    const request = ++this.request,
      key = this.key();
    this.loading.set(true);
    this.message.set('');
    try {
      const query = `?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}&search=${encodeURIComponent(this.appliedSearch)}&sortBy=name&descending=${this.table.descending()}`;
      if (this.view() === 'list') {
        const data = await this.session.get<PageWindow<PersonAccess>>(
          this.base() + '/users' + query,
        );
        if (request === this.request && key === this.key()) this.rows.set(this.table.read(data));
      } else {
        const person = await this.session.get<PersonAccess>(
          this.base() + '/users/' + this.record(),
        );
        if (request !== this.request || key !== this.key()) return;
        this.selected.set(person);
        this.invite.reset({ email: person.contactEmail ?? '' });
        this.change.reset({ status: person.isEnabled ? 'active' : 'disabled', reason: '' });
        if (this.view() === 'history') {
          const data = await this.session.get<PageWindow<Audit>>(
            this.base() +
              `/users/${this.record()}/history?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}`,
          );
          if (request === this.request && key === this.key()) this.audit.set(this.table.read(data));
        }
      }
    } catch (error) {
      if (request === this.request && key === this.key())
        this.message.set(
          apiErrorMessage(error, $localize`No s’ha pogut carregar la gestió d’usuaris.`),
        );
    } finally {
      if (request === this.request && key === this.key()) this.loading.set(false);
    }
  }
  protected filter() {
    this.appliedSearch = this.search.value.trim();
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
  protected async issue() {
    const person = this.selected();
    if (!person || person.isArchived || person.userId || this.busy() || this.invite.invalid) return;
    const operation = ++this.operation,
      key = this.key();
    this.busy.set(true);
    this.message.set('');
    this.token.set('');
    try {
      const data = await this.session.post<{ token: string; expiresAt: string }>(
        this.base() + '/invitations',
        { personId: person.personId, email: this.invite.controls.email.value },
      );
      if (operation === this.operation && key === this.key()) {
        this.token.set(data.token);
        this.tokenExpiry.set(data.expiresAt);
      }
    } catch (error) {
      if (operation === this.operation && key === this.key())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut crear la invitació. Revisa la persona, el correu i si ja té usuari.`,
          ),
        );
    } finally {
      if (operation === this.operation && key === this.key()) this.busy.set(false);
    }
  }
  protected async save() {
    const person = this.selected();
    if (!person?.userId || person.isArchived || person.isSelf || this.busy() || this.change.invalid)
      return;
    const operation = ++this.operation,
      key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.base() + '/users/' + person.personId,
        {
          version: person.version,
          enabled: this.change.controls.status.value === 'active',
          reason: this.change.controls.reason.value,
        },
        'PUT',
      );
      if (operation === this.operation && key === this.key()) this.back();
    } catch (error) {
      if (operation === this.operation && key === this.key())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut canviar l’accés. No pots modificar el teu propi accés ni deixar la comunitat sense administrador.`,
          ),
        );
    } finally {
      if (operation === this.operation && key === this.key()) this.busy.set(false);
    }
  }
  protected async revoke() {
    const person = this.selected();
    if (
      !person?.invitationId ||
      !person.invitationVersion ||
      this.busy() ||
      this.change.controls.reason.invalid
    )
      return;
    const operation = ++this.operation,
      key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.base() + `/users/${person.personId}/invitations/${person.invitationId}/revoke`,
        { version: person.invitationVersion, reason: this.change.controls.reason.value },
      );
      if (operation === this.operation && key === this.key()) this.back();
    } catch (error) {
      if (operation === this.operation && key === this.key())
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut revocar la invitació.`));
    } finally {
      if (operation === this.operation && key === this.key()) this.busy.set(false);
    }
  }
  protected status(person: PersonAccess) {
    if (person.userId) return person.isEnabled ? $localize`Actiu` : $localize`Desactivat`;
    if (person.invitationId && person.invitationExpiresAt)
      return new Date(person.invitationExpiresAt).getTime() > Date.now()
        ? $localize`Invitació pendent`
        : $localize`Invitació caducada`;
    return $localize`Sense usuari`;
  }
  protected instant(at: string) {
    return this.clock().formatter.format(new Date(at));
  }
  protected actor(item: Audit) {
    return (
      item.actorName ||
      (item.source === 'Migration'
        ? $localize`Migració`
        : item.source === 'LocalOperator'
          ? $localize`Operador local`
          : $localize`Compte d’usuari`)
    );
  }
  protected action(value: string) {
    return (
      {
        Invited: $localize`Invitació creada`,
        Accepted: $localize`Invitació acceptada`,
        InvitationRevoked: $localize`Invitació revocada`,
        AccessChanged: $localize`Accés modificat`,
        Granted: $localize`Accés concedit`,
        LegacyLinked: $localize`Vincle inicial`,
        LocalRoleAssigned: $localize`Rol assignat per operador`,
      }[value] ?? value
    );
  }
}
