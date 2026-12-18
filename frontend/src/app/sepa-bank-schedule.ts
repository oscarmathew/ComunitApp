/// <reference types="@angular/localize" />
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { UI_IMPORTS } from './shared/ui-imports';

export type CollectionCalendar = 'Target' | 'Weekdays';

export interface CollectionScheduleTerms {
  leadBusinessDays: number;
  safetyBusinessDays: number;
  cutoff: string;
  timeZoneId: string;
  calendar: CollectionCalendar;
  signatures: number;
  confirmationReference: string | null;
  confirmed: boolean;
  updatedBy: string;
  updatedByName: string | null;
  updatedAt: string;
}

export interface CollectionScheduleCheck {
  earliestCollectionDate: string;
  collectionDate: string | null;
  deadline: string | null;
  businessDay: boolean | null;
  late: boolean | null;
}

export interface CollectionScheduleView {
  accountId: string;
  accountName: string;
  version: number;
  terms: CollectionScheduleTerms | null;
  check: CollectionScheduleCheck | null;
}

export const scheduleCalendarLabel = (calendar: CollectionCalendar) =>
  calendar === 'Target'
    ? $localize`Calendari TARGET2 (festius interbancaris europeus)`
    : $localize`Dies laborables (dilluns a divendres)`;

@Component({
  selector: 'app-sepa-bank-schedule',
  imports: [ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './sepa-bank-schedule.html',
})
export class SepaBankSchedule {
  readonly communityId = input.required<string>();
  readonly accountId = input.required<string>();
  readonly timeZone = input('UTC');
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly view = signal<CollectionScheduleView | null>(null);
  protected readonly editing = signal(false);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly confirmationCleared = signal(false);
  protected readonly calendarLabel = scheduleCalendarLabel;
  private request = 0;
  protected readonly form = new FormGroup({
    leadBusinessDays: new FormControl(2, {
      nonNullable: true,
      validators: [Validators.required, Validators.min(0), Validators.max(15)],
    }),
    safetyBusinessDays: new FormControl(1, {
      nonNullable: true,
      validators: [Validators.required, Validators.min(0), Validators.max(10)],
    }),
    cutoff: new FormControl('', { nonNullable: true, validators: Validators.required }),
    timeZoneId: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(64)],
    }),
    calendar: new FormControl<CollectionCalendar>('Target', { nonNullable: true }),
    signatures: new FormControl(1, {
      nonNullable: true,
      validators: [Validators.required, Validators.min(1), Validators.max(5)],
    }),
    confirmationReference: new FormControl('', {
      nonNullable: true,
      validators: Validators.maxLength(200),
    }),
  });

  constructor() {
    effect(() => {
      const community = this.communityId();
      const account = this.accountId();
      untracked(() => {
        this.close();
        void this.load(community, account);
      });
    });
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.guardConfirmation());
  }

  // A bank confirmation covers the terms it was given for; the safety margin is internal and keeps it.
  private guardConfirmation() {
    const terms = this.view()?.terms;
    if (!this.editing() || !terms?.confirmationReference) return;
    const value = this.form.getRawValue();
    const changed =
      Number(value.leadBusinessDays) !== terms.leadBusinessDays ||
      (value.cutoff ?? '').slice(0, 5) !== this.cutoffLabel(terms.cutoff) ||
      (value.timeZoneId ?? '').trim() !== terms.timeZoneId ||
      value.calendar !== terms.calendar ||
      Number(value.signatures) !== terms.signatures;
    if (changed && (value.confirmationReference ?? '').trim() === terms.confirmationReference) {
      this.form.controls.confirmationReference.setValue('', { emitEvent: false });
      this.confirmationCleared.set(true);
    }
  }

  private path(community = this.communityId(), account = this.accountId()) {
    return `/api/communities/${community}/sepa-settings/schedules/${account}`;
  }

  protected formatInstant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }

  protected cutoffLabel(value: string) {
    return value.slice(0, 5);
  }

  protected get invalid() {
    return this.form.invalid || !this.form.controls.timeZoneId.value.trim();
  }

  private async load(community = this.communityId(), account = this.accountId()) {
    const request = ++this.request;
    this.loading.set(true);
    this.view.set(null);
    this.message.set('');
    try {
      const view = await this.session.get<CollectionScheduleView>(this.path(community, account));
      if (request !== this.request) return false;
      this.view.set(view);
      return true;
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’han pogut carregar els terminis del banc.`);
      return false;
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  protected edit() {
    const view = this.view();
    if (!view || this.busy()) return;
    const terms = view.terms;
    this.form.reset({
      leadBusinessDays: terms?.leadBusinessDays ?? 2,
      safetyBusinessDays: terms?.safetyBusinessDays ?? 1,
      cutoff: terms ? this.cutoffLabel(terms.cutoff) : '',
      timeZoneId: terms?.timeZoneId ?? this.timeZone(),
      calendar: terms?.calendar ?? 'Target',
      signatures: terms?.signatures ?? 1,
      confirmationReference: terms?.confirmationReference ?? '',
    });
    this.message.set('');
    this.confirmationCleared.set(false);
    this.editing.set(true);
  }

  protected close() {
    this.editing.set(false);
    this.form.reset();
  }

  protected cancel() {
    this.close();
    this.message.set('');
  }

  protected reload() {
    this.close();
    void this.load();
  }

  protected async save() {
    const view = this.view();
    if (!view || this.busy() || !this.editing() || this.invalid) return;
    const community = this.communityId();
    const account = this.accountId();
    const value = this.form.getRawValue();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(community, account),
        {
          expectedVersion: view.version,
          leadBusinessDays: value.leadBusinessDays,
          safetyBusinessDays: value.safetyBusinessDays,
          cutoff: `${value.cutoff.slice(0, 5)}:00`,
          timeZoneId: value.timeZoneId.trim(),
          calendar: value.calendar,
          signatures: value.signatures,
          confirmationReference: value.confirmationReference.trim() || null,
        },
        'PUT',
      );
      if (community !== this.communityId() || account !== this.accountId()) return;
      this.close();
      if (await this.load(community, account))
        this.message.set($localize`Terminis desats. La versió anterior es conserva.`);
    } catch (error) {
      if (community === this.communityId() && account === this.accountId())
        this.message.set(
          apiErrorMessage(error, $localize`No s’han pogut desar els terminis del banc.`),
        );
    } finally {
      this.busy.set(false);
    }
  }
}
