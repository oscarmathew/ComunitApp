/// <reference types="@angular/localize" />
import { DestroyRef } from '@angular/core';
import { AppNavigation, NavigationState } from './app-navigation';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCalendarX, lucideFilePenLine } from '@ng-icons/lucide';
import { communityClock } from './shared/community-clock';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { SessionService } from './session.service';
import { LIST_IMPORTS } from './shared/list-controls';
import { TableView, PageWindow } from './shared/table-view';
import { AssessmentReceipts } from './assessment-receipts';
import { UI_IMPORTS } from './shared/ui-imports';

interface OwnershipDetails {
  id: string;
  propertyId: string;
  personId: string;
  personName: string;
  validFrom: string;
  validTo: string | null;
  version: number;
  isSuperseded?: boolean;
}
interface OwnershipCorrectionDetails {
  id: string;
  originalOwnershipId: string;
  replacementOwnershipId: string;
  originalPersonName: string;
  originalValidFrom: string;
  originalValidTo: string | null;
  replacementPersonName: string;
  replacementValidFrom: string;
  replacementValidTo: string | null;
  reason: string;
  correctedByName: string | null;
  correctedAt: string;
}

interface PersonOption {
  id: string;
  name: string;
}

@Component({
  viewProviders: [provideIcons({ lucideCalendarX, lucideFilePenLine })],
  selector: 'app-ownerships',
  imports: [
    AssessmentReceipts,
    NgIcon,
    CivilDatePipe,
    ReactiveFormsModule,
    ...LIST_IMPORTS,
    ...UI_IMPORTS,
  ],
  templateUrl: './ownerships.html',
})
export class Ownerships {
  protected readonly createTitle = $localize`Afegeix un titular`;
  protected readonly correctionTitle = $localize`Rectifica la titularitat`;
  protected readonly table = new TableView('validFrom', true);
  protected readonly sortOptions = [
    { value: 'name', label: $localize`Persona` },
    { value: 'validFrom', label: $localize`Des de` },
    { value: 'validTo', label: $localize`Fins a (inclòs)` },
  ];
  readonly communityId = input.required<string>();
  readonly propertyId = input.required<string>();
  readonly propertyName = input.required<string>();
  readonly timeZone = input('UTC');
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private panelRequest = 0;
  private readonly locale = inject(LOCALE_ID);
  private readonly auditClock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly auditTimeZone = computed(() => this.auditClock().zone);
  protected readonly corrections = signal<OwnershipCorrectionDetails[]>([]);
  protected readonly historyPage = signal(1);
  protected readonly correcting = signal<OwnershipDetails | null>(null);
  protected readonly correctionReason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.maxLength(1000)],
  });
  protected readonly administrationLabel = $localize`Compte d’administració`;

  protected readonly mode = signal<'list' | 'create' | 'end' | 'correct' | 'history'>('list');
  protected readonly ownerships = signal<OwnershipDetails[]>([]);
  protected readonly ending = signal<OwnershipDetails | null>(null);
  protected readonly people = signal<PersonOption[]>([]);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly loadingPeople = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  private request = 0;
  private peopleRequest = 0;
  protected readonly personSearch = new FormControl('', { nonNullable: true });
  protected readonly peopleHasNext = signal(false);
  protected readonly selectedPerson = signal<PersonOption | null>(null);
  protected readonly activeOption = signal(-1);
  private readonly peopleSearch = signal('');
  protected readonly showPeopleOptions = computed(
    () => !this.selectedPerson() && this.peopleSearch() !== '',
  );
  private peopleSearchTimer: ReturnType<typeof setTimeout> | undefined;
  protected readonly createForm = new FormGroup({
    personId: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    validFrom: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    validTo: new FormControl('', { nonNullable: true }),
  });
  protected readonly endForm = new FormGroup({
    validTo: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      ++this.panelRequest;
      ++this.peopleRequest;
      clearTimeout(this.peopleSearchTimer);
    });
    effect(() => {
      const community = this.communityId();
      const property = this.propertyId();
      untracked(() => {
        this.page.set(1);
        this.cancel();
        this.message.set('');
        this.people.set([]);
        ++this.peopleRequest;
        void this.load(community, property);
      });
    });
    effect(() => {
      const route = this.navigation?.state();
      const community = this.communityId();
      const property = this.propertyId();
      untracked(() => {
        if (route) void this.restorePanel(route, community, property);
      });
    });
  }

  private async restorePanel(
    route: NavigationState,
    community: string,
    property: string,
  ): Promise<void> {
    const request = ++this.panelRequest;
    if (
      route.section !== 'properties' ||
      route.community !== community ||
      route.view !== 'ownerships' ||
      route.record !== property
    )
      return;
    if (!route.panel) {
      if (this.mode() !== 'list') this.returnToList();
      return;
    }
    if (route.panel === 'create') {
      if (this.mode() !== 'create') this.create();
      return;
    }
    if (route.panel === 'history') {
      if (this.mode() !== 'history') this.history();
      return;
    }
    const [mode, id] = route.panel.split(':');
    if (!id || !['end', 'correct'].includes(mode)) {
      this.closePanel();
      return;
    }
    if (this.mode() === mode && (this.ending()?.id === id || this.correcting()?.id === id)) return;
    try {
      const row =
        this.ownerships().find((item) => item.id === id) ??
        (await this.session.get<OwnershipDetails>(this.path() + '/' + encodeURIComponent(id)));
      if (
        request !== this.panelRequest ||
        community !== this.communityId() ||
        property !== this.propertyId()
      )
        return;
      if (row.isSuperseded || (mode === 'end' && row.validTo)) {
        this.closePanel();
        return;
      }
      if (mode === 'end') this.end(row);
      else this.correct(row);
    } catch {
      if (request === this.panelRequest) this.closePanel();
    }
  }
  protected closePanel(): void {
    this.cancel();
    this.navigation?.up('ownerships', this.propertyId());
  }

  private path(community = this.communityId(), property = this.propertyId()): string {
    return `/api/communities/${community}/properties/${property}/ownerships`;
  }

  private async load(community = this.communityId(), property = this.propertyId()): Promise<void> {
    const request = ++this.request;
    this.loading.set(true);
    this.ownerships.set([]);
    try {
      const rows = await this.session.get<PageWindow<OwnershipDetails> | OwnershipDetails[]>(
        this.path(community, property) +
          `?page=${this.page()}&pageSize=${this.table.preferences.tablePageSize()}${this.table.query()}`,
      );
      if (
        request === this.request &&
        community === this.communityId() &&
        property === this.propertyId()
      )
        this.ownerships.set(this.table.read(rows));
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’han pogut carregar les titularitats.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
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
    this.cancel();
    this.message.set('');
    void this.load();
  }

  protected create(): void {
    this.cancel();
    this.message.set('');
    this.mode.set('create');
    this.navigation?.panel('create');
  }

  protected onPersonSearch(): void {
    this.resetPeopleSearch();
    this.createForm.controls.personId.reset();
    const term = this.personSearch.value.trim();
    this.peopleSearch.set(term);
    if (!term) return;
    this.loadingPeople.set(true);
    this.peopleSearchTimer = setTimeout(() => {
      void this.loadPeople();
    }, 200);
  }
  protected onPersonKeydown(event: KeyboardEvent): void {
    if (!this.showPeopleOptions()) return;
    const options = this.people();
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      this.personSearch.reset();
      this.resetPeopleSearch();
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      const option = options[this.activeOption()];
      if (option) this.pickPerson(option);
      return;
    }
    if (!options.length || (event.key !== 'ArrowDown' && event.key !== 'ArrowUp')) return;
    event.preventDefault();
    const step = event.key === 'ArrowDown' ? 1 : -1;
    this.activeOption.update(
      (index) => (Math.max(index, step > 0 ? -1 : 0) + step + options.length) % options.length,
    );
  }
  protected pickPerson(person: PersonOption): void {
    this.resetPeopleSearch();
    this.createForm.controls.personId.setValue(person.id);
    this.selectedPerson.set(person);
    this.personSearch.setValue(person.name);
  }
  protected changePerson(): void {
    this.resetPeopleSearch();
    this.createForm.controls.personId.reset();
    this.selectedPerson.set(null);
    this.personSearch.reset();
    setTimeout(() => document.getElementById('ownership-person-search')?.focus());
  }
  private resetPeopleSearch(): void {
    clearTimeout(this.peopleSearchTimer);
    ++this.peopleRequest;
    this.peopleSearch.set('');
    this.people.set([]);
    this.peopleHasNext.set(false);
    this.activeOption.set(-1);
    this.loadingPeople.set(false);
  }
  private async loadPeople(): Promise<void> {
    clearTimeout(this.peopleSearchTimer);
    const request = ++this.peopleRequest;
    const community = this.communityId();
    this.loadingPeople.set(true);
    this.people.set([]);
    try {
      const data = await this.session.get<PageWindow<PersonOption>>(
        `/api/communities/${community}/people?window=true&page=1&pageSize=10&sortBy=name&search=${encodeURIComponent(this.peopleSearch())}`,
      );
      if (request === this.peopleRequest && community === this.communityId()) {
        this.people.set(data.items);
        this.peopleHasNext.set(data.hasNext);
        this.activeOption.set(data.items.length ? 0 : -1);
      }
    } catch {
      if (request === this.peopleRequest)
        this.message.set($localize`No s’han pogut carregar les persones.`);
    } finally {
      if (request === this.peopleRequest) this.loadingPeople.set(false);
    }
  }

  protected end(ownership: OwnershipDetails): void {
    this.cancel();
    this.message.set('');
    this.ending.set(ownership);
    this.mode.set('end');
    this.navigation?.panel('end:' + ownership.id);
  }

  protected cancel(): void {
    this.resetPeopleSearch();
    this.selectedPerson.set(null);
    this.personSearch.reset();
    this.message.set('');
    this.mode.set('list');
    this.ending.set(null);
    this.correcting.set(null);
    this.correctionReason.reset();
    this.corrections.set([]);
    this.createForm.reset();
    this.endForm.reset();
  }

  protected get invalidCreatePeriod(): boolean {
    const { validFrom, validTo } = this.createForm.getRawValue();
    return !!validTo && validTo < validFrom;
  }

  protected get invalidCorrection(): boolean {
    if (this.mode() !== 'correct') return false;
    const old = this.correcting();
    const values = this.createForm.getRawValue();
    return (
      !old ||
      this.correctionReason.invalid ||
      !this.correctionReason.value.trim() ||
      (old.personId === values.personId &&
        old.validFrom === values.validFrom &&
        old.validTo === (values.validTo || null))
    );
  }

  protected correct(ownership: OwnershipDetails): void {
    if (ownership.isSuperseded) return;
    this.cancel();
    this.correcting.set(ownership);
    this.mode.set('correct');
    this.navigation?.panel('correct:' + ownership.id);
    this.createForm.setValue({
      personId: ownership.personId,
      validFrom: ownership.validFrom,
      validTo: ownership.validTo ?? '',
    });
    this.pickPerson({ id: ownership.personId, name: ownership.personName });
  }

  protected auditTime(value: string): string {
    return this.auditClock().formatter.format(new Date(value));
  }

  protected history(): void {
    this.cancel();
    this.mode.set('history');
    this.navigation?.panel('history');
    this.historyPage.set(1);
    void this.loadHistory();
  }

  protected historyPageChange(delta: number): void {
    this.historyPage.update((page) => Math.max(1, page + delta));
    void this.loadHistory();
  }

  private async loadHistory(): Promise<void> {
    const request = ++this.request;
    const community = this.communityId();
    const property = this.propertyId();
    this.loading.set(true);
    this.corrections.set([]);
    try {
      const rows = await this.session.get<OwnershipCorrectionDetails[]>(
        this.path() + `/corrections?page=${this.historyPage()}&pageSize=50`,
      );
      if (
        request === this.request &&
        community === this.communityId() &&
        property === this.propertyId()
      )
        this.corrections.set(rows);
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar l’historial de rectificacions.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  protected returnToList(): void {
    this.navigation?.up('ownerships', this.propertyId());
    this.cancel();
    void this.load();
  }

  protected async save(): Promise<void> {
    if (
      this.busy() ||
      this.createForm.invalid ||
      this.invalidCreatePeriod ||
      this.invalidCorrection ||
      (this.mode() !== 'create' && this.mode() !== 'correct')
    )
      return;
    const correction = this.correcting();
    const community = this.communityId();
    const property = this.propertyId();
    this.busy.set(true);
    this.message.set('');
    try {
      const values = this.createForm.getRawValue();
      const body = { ...values, validTo: values.validTo || null };
      if (correction)
        await this.session.post(this.path() + `/${correction.id}/corrections`, {
          ...body,
          reason: this.correctionReason.value.trim(),
          version: correction.version,
        });
      else await this.session.post(this.path(), body);
      if (community !== this.communityId() || property !== this.propertyId()) return;
      this.cancel();
      this.navigation?.up('ownerships', this.propertyId());
      this.page.set(1);
      await this.load();
      this.message.set(
        correction
          ? $localize`Rectificació registrada. Es conserven les dades originals.`
          : $localize`Titularitat registrada.`,
      );
    } catch (error) {
      if (community !== this.communityId() || property !== this.propertyId()) return;
      this.message.set(
        error instanceof HttpErrorResponse && error.status === 409
          ? correction
            ? $localize`Les dades han canviat o el període se superposa. Recarrega i revisa l’històric abans de rectificar.`
            : $localize`Aquesta persona ja té un període de titularitat que se superposa. Revisa l’històric abans de tornar-la a afegir.`
          : apiErrorMessage(
              error,
              $localize`No s’ha pogut registrar la titularitat. Revisa la persona, la data i els permisos.`,
            ),
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected async finish(): Promise<void> {
    const ending = this.ending();
    if (this.busy() || !ending || this.endForm.invalid || this.mode() !== 'end') return;
    const community = this.communityId();
    const property = this.propertyId();
    if (this.endForm.controls.validTo.value < ending.validFrom) {
      this.message.set($localize`La data final no pot ser anterior a la data inicial.`);
      return;
    }
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path() + `/${ending.id}/end`,
        { ...this.endForm.getRawValue(), version: ending.version },
        'PUT',
      );
      if (community !== this.communityId() || property !== this.propertyId()) return;
      this.cancel();
      this.navigation?.up('ownerships', this.propertyId());
      await this.load();
      this.message.set($localize`Finalització registrada. Es conserva l’històric.`);
    } catch (error) {
      if (community === this.communityId() && property === this.propertyId())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut finalitzar la titularitat. Revisa la data i els permisos.`,
          ),
        );
    } finally {
      this.busy.set(false);
    }
  }
}
