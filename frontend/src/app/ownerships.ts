/// <reference types="@angular/localize" />
import { CivilDatePipe } from './shared/civil-date.pipe';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';

interface OwnershipDetails {
  id: string;
  propertyId: string;
  personId: string;
  personName: string;
  validFrom: string;
  validTo: string | null;
  version: number;
}
interface PersonOption {
  id: string;
  name: string;
}

@Component({
  selector: 'app-ownerships',
  imports: [CivilDatePipe, ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './ownerships.html',
})
export class Ownerships {
  readonly communityId = input.required<string>();
  readonly propertyId = input.required<string>();
  readonly propertyName = input.required<string>();
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  protected readonly mode = signal<'list' | 'create' | 'end'>('list');
  protected readonly ownerships = signal<OwnershipDetails[]>([]);
  protected readonly ending = signal<OwnershipDetails | null>(null);
  protected readonly people = signal<PersonOption[]>([]);
  protected readonly peoplePage = signal(1);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly loadingPeople = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  private request = 0;
  private peopleRequest = 0;
  private peopleSearch = '';
  protected readonly personSearch = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.personSearch });
  protected readonly createForm = new FormGroup({
    personId: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    validFrom: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    validTo: new FormControl('', { nonNullable: true }),
  });
  protected readonly endForm = new FormGroup({
    validTo: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  constructor() {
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
  }

  private path(community = this.communityId(), property = this.propertyId()): string {
    return `/api/communities/${community}/properties/${property}/ownerships`;
  }

  private async load(community = this.communityId(), property = this.propertyId()): Promise<void> {
    const request = ++this.request;
    this.loading.set(true);
    this.ownerships.set([]);
    try {
      const rows = await this.session.get<OwnershipDetails[]>(
        this.path(community, property) + `?page=${this.page()}&pageSize=50`,
      );
      if (
        request === this.request &&
        community === this.communityId() &&
        property === this.propertyId()
      )
        this.ownerships.set(rows);
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’han pogut carregar les titularitats.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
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
    this.peopleSearch = '';
    this.personSearch.reset();
    this.peoplePage.set(1);
    void this.loadPeople();
  }

  protected searchPeople(): void {
    this.peopleSearch = this.personSearch.value.trim();
    this.peoplePage.set(1);
    void this.loadPeople();
  }

  protected changePeoplePage(delta: number): void {
    this.peoplePage.update((page) => Math.max(1, page + delta));
    void this.loadPeople();
  }

  private async loadPeople(): Promise<void> {
    const request = ++this.peopleRequest;
    const community = this.communityId();
    this.loadingPeople.set(true);
    this.people.set([]);
    this.createForm.controls.personId.reset();
    try {
      const people = await this.session.get<PersonOption[]>(
        `/api/communities/${community}/people?page=${this.peoplePage()}&pageSize=50&search=${encodeURIComponent(this.peopleSearch)}`,
      );
      if (request === this.peopleRequest && community === this.communityId())
        this.people.set(people);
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
  }

  protected cancel(): void {
    this.message.set('');
    this.mode.set('list');
    this.ending.set(null);
    this.createForm.reset();
    this.endForm.reset();
    ++this.peopleRequest;
    this.loadingPeople.set(false);
  }

  protected get invalidCreatePeriod(): boolean {
    const { validFrom, validTo } = this.createForm.getRawValue();
    return !!validTo && validTo < validFrom;
  }

  protected async save(): Promise<void> {
    if (
      this.busy() ||
      this.createForm.invalid ||
      this.invalidCreatePeriod ||
      this.mode() !== 'create'
    )
      return;
    const community = this.communityId();
    const property = this.propertyId();
    this.busy.set(true);
    this.message.set('');
    try {
      const values = this.createForm.getRawValue();
      await this.session.post(this.path(), { ...values, validTo: values.validTo || null });
      if (community !== this.communityId() || property !== this.propertyId()) return;
      this.cancel();
      this.page.set(1);
      await this.load();
      this.message.set($localize`Titularitat registrada.`);
    } catch (error) {
      if (community !== this.communityId() || property !== this.propertyId()) return;
      this.message.set(
        error instanceof HttpErrorResponse && error.status === 409
          ? $localize`Aquesta persona ja té un període de titularitat que se superposa. Revisa l’històric abans de tornar-la a afegir.`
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
