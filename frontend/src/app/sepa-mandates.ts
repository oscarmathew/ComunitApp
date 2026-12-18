import { DatePipe } from '@angular/common';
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
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { SessionService } from './session.service';
import { ZardCheckboxComponent } from './shared/checkbox';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { TablePager } from './shared/list-controls';
import { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';

interface Mandate {
  id: string;
  creditorIdentifier: string;
  reference: string;
  signedOn: string;
  maskedIban: string;
  evidenceReference: string;
  revokedAt: string | null;
  revocationReason: string | null;
  holderName: string | null;
  holderVersion: number;
}

interface HolderChange {
  version: number;
  name: string;
  evidenceReference: string;
  reason: string | null;
  actorName: string | null;
  recordedAt: string;
}

@Component({
  selector: 'app-sepa-mandates',
  imports: [
    ReactiveFormsModule,
    CivilDatePipe,
    DatePipe,
    TablePager,
    ZardCheckboxComponent,
    ...UI_IMPORTS,
  ],
  templateUrl: './sepa-mandates.html',
})
export class SepaMandates {
  readonly communityId = input.required<string>();
  readonly personId = input.required<string>();
  readonly personName = input.required<string>();
  readonly archived = input(false);
  readonly back = output();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly forms = inject(FormBuilder).nonNullable;
  protected readonly page = signal<PageWindow<Mandate> | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly registering = signal(false);
  protected readonly revoking = signal<Mandate | null>(null);
  protected readonly holding = signal<Mandate | null>(null);
  protected readonly holders = signal<HolderChange[] | null>(null);
  protected readonly registration = this.forms.group({
    creditorIdentifier: [
      '',
      [Validators.required, Validators.minLength(16), Validators.maxLength(16)],
    ],
    reference: ['', [Validators.required, Validators.maxLength(35)]],
    signedOn: ['', Validators.required],
    iban: ['', [Validators.required, Validators.maxLength(32)]],
    holderName: ['', [Validators.required, Validators.maxLength(70)]],
    evidenceReference: ['', [Validators.required, Validators.maxLength(200)]],
  });
  protected readonly revocation = this.forms.group({
    reason: ['', [Validators.required, Validators.maxLength(200)]],
  });
  protected readonly holder = this.forms.group({
    name: ['', [Validators.required, Validators.maxLength(70)]],
    evidenceReference: ['', [Validators.required, Validators.maxLength(200)]],
    reason: ['', [Validators.required, Validators.maxLength(200)]],
    verified: [false, Validators.requiredTrue],
  });
  private request = 0;
  private requestId = '';
  private holderRequestId = '';

  constructor() {
    this.registration.valueChanges.subscribe(() => (this.requestId = ''));
    this.holder.valueChanges.subscribe(() => (this.holderRequestId = ''));
    effect(() => {
      const community = this.communityId();
      const person = this.personId();
      untracked(() => {
        this.page.set(null);
        this.busy.set(false);
        this.cancel();
        void this.load(1, 50, community, person);
      });
    });
  }

  private path(community: string) {
    return `/api/communities/${community}/sepa-mandates`;
  }

  protected async load(
    page = 1,
    size = 50,
    community = this.communityId(),
    person = this.personId(),
  ) {
    const request = ++this.request;
    this.error.set('');
    this.loading.set(true);
    try {
      const result = await this.session.get<PageWindow<Mandate>>(
        `${this.path(community)}?personId=${person}&page=${page}&pageSize=${size}`,
      );
      if (this.current(request, community, person)) this.page.set(result);
    } catch {
      if (this.current(request, community, person))
        this.error.set($localize`No s’han pogut carregar els mandats SEPA.`);
    } finally {
      if (this.current(request, community, person)) this.loading.set(false);
    }
  }

  private current(request: number, community: string, person: string) {
    return (
      !this.destroy.destroyed &&
      request === this.request &&
      community === this.communityId() &&
      person === this.personId()
    );
  }

  protected cancel() {
    this.registration.reset();
    this.revocation.reset();
    this.holder.reset();
    this.registering.set(false);
    this.revoking.set(null);
    this.holding.set(null);
    this.holders.set(null);
    this.error.set('');
    this.notice.set('');
  }

  // The account holder may differ from the owner; the payer name is only a starting point.
  protected startRegistration() {
    this.cancel();
    this.registration.controls.holderName.setValue(this.personName().trim().slice(0, 70));
    this.registering.set(true);
  }

  protected async openHolder(mandate: Mandate) {
    this.cancel();
    this.holding.set(mandate);
    // The first holder of a legacy mandate needs no change reason.
    const reason = this.holder.controls.reason;
    if (mandate.holderVersion === 0) reason.setValidators(Validators.maxLength(200));
    else reason.setValidators([Validators.required, Validators.maxLength(200)]);
    reason.updateValueAndValidity();
    const shown = () => !this.destroy.destroyed && this.holding() === mandate;
    try {
      const rows = await this.session.get<HolderChange[]>(
        `${this.path(this.communityId())}/${mandate.id}/holders`,
      );
      if (shown()) this.holders.set(rows);
    } catch {
      if (shown()) this.error.set($localize`No s’ha pogut carregar l’historial del titular.`);
    }
  }

  protected async changeHolder() {
    const mandate = this.holding();
    if (!mandate || mandate.revokedAt || this.archived() || this.holder.invalid || this.busy())
      return;
    const values = this.holder.getRawValue();
    this.holderRequestId ||= crypto.randomUUID();
    await this.save(
      `/${mandate.id}/holders`,
      {
        requestId: this.holderRequestId,
        version: mandate.holderVersion,
        name: values.name,
        evidenceReference: values.evidenceReference,
        reason: values.reason.trim() || null,
        verified: values.verified,
      },
      $localize`Titular del mandat actualitzat.`,
      $localize`No s’ha pogut canviar el titular. Revisa les dades i torna-ho a provar.`,
      this.page()?.page ?? 1,
    );
  }

  protected async register() {
    if (this.archived() || !this.registering() || this.registration.invalid || this.busy()) return;
    const values = this.registration.getRawValue();
    this.requestId ||= crypto.randomUUID();
    await this.save(
      '',
      {
        ...values,
        creditorIdentifier: values.creditorIdentifier.trim().toUpperCase(),
        requestId: this.requestId,
        personId: this.personId(),
      },
      $localize`Mandat registrat.`,
      $localize`No s’ha pogut registrar el mandat. Revisa les dades i torna-ho a provar.`,
      1,
    );
  }

  protected async revoke() {
    const mandate = this.revoking();
    if (!mandate || this.revocation.invalid || this.busy()) return;
    await this.save(
      `/${mandate.id}/revocations`,
      this.revocation.getRawValue(),
      $localize`Mandat revocat.`,
      $localize`No s’ha pogut revocar el mandat. Revisa el motiu i torna-ho a provar.`,
      this.page()?.page ?? 1,
    );
  }

  private async save(suffix: string, body: object, notice: string, fallback: string, page: number) {
    const community = this.communityId();
    const person = this.personId();
    const request = ++this.request;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.post<Mandate>(this.path(community) + suffix, body);
      if (this.current(request, community, person)) {
        this.cancel();
        this.notice.set(notice);
        this.busy.set(false);
        await this.load(page, this.page()?.pageSize);
      }
    } catch (error) {
      if (this.current(request, community, person)) {
        this.error.set(apiErrorMessage(error, fallback));
      }
    } finally {
      if (this.current(request, community, person)) this.busy.set(false);
    }
  }
}
