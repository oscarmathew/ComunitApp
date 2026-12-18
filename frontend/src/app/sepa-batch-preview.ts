import {
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  output,
  signal,
  untracked,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import {
  FormBuilder,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { AppNavigation } from './app-navigation';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { CollectionScheduleView } from './sepa-bank-schedule';
import { SepaSettingsState } from './sepa-settings';
import { SessionService } from './session.service';
import { SepaBatchDetail } from './sepa-batches';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { ZardCheckboxComponent } from './shared/checkbox';
import { TablePager } from './shared/list-controls';
import { UI_IMPORTS } from './shared/ui-imports';

interface BatchPreview {
  readyCount: number;
  blockedCount: number;
  total: string;
  profileVersion?: number | null;
  items: {
    id: string;
    property: string;
    kind: string;
    version?: number;
    mandateId?: string | null;
    propertyName: string;
    payerName: string;
    dueDate: string;
    amount: string;
    mandateReference: string | null;
    maskedIban: string | null;
    blocker:
      | 'missing'
      | 'ambiguous'
      | 'returned'
      | 'reserved'
      | 'account'
      | 'amount'
      | 'payerName'
      | 'holder'
      | 'concept'
      | null;
    reservedBatch?: string | null;
    returnId?: string | null;
    returnReason?: string | null;
    issuedAmount?: string | null;
  }[];
}

type BatchRow = BatchPreview['items'][number];

@Component({
  selector: 'app-sepa-batch-preview',
  imports: [ReactiveFormsModule, CivilDatePipe, TablePager, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './sepa-batch-preview.html',
})
export class SepaBatchPreview {
  readonly communityId = input.required<string>();
  readonly back = output();
  readonly saved = output<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private readonly locale = inject(LOCALE_ID);
  protected readonly profile = signal<SepaSettingsState | null>(null);
  private profileRequest = 0;
  protected readonly filters = inject(FormBuilder).nonNullable.group({
    creditorIdentifier: [
      '',
      [Validators.required, Validators.minLength(16), Validators.maxLength(16)],
    ],
    from: ['', Validators.required],
    to: ['', Validators.required],
    collectionDate: ['', Validators.required],
  });
  protected readonly preview = signal<BatchPreview | null>(null);
  protected readonly schedule = signal<CollectionScheduleView | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(25);
  protected readonly reviewing = signal<BatchRow | null>(null);
  protected readonly saving = signal(false);
  protected readonly reviewError = signal('');
  protected readonly reviewForm = new FormGroup({
    note: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000), Validators.pattern(/\S/)],
    }),
  });
  protected readonly reviewTitle = $localize`Es pot tornar a cobrar`;
  protected readonly confirmTitle = $localize`Confirma l’esborrany del lot`;
  protected checks = new Map<string, FormControl<boolean>>();
  private readonly excluded = signal<ReadonlySet<string>>(new Set());
  protected readonly selection = computed(() => {
    const excluded = this.excluded();
    return (this.preview()?.items ?? []).filter(
      (row) => !row.blocker && !!row.mandateId && !excluded.has(this.key(row)),
    );
  });
  protected readonly selectedTotal = computed(() =>
    this.selection().reduce((sum, row) => sum + cents(row.amount), 0n),
  );
  protected readonly excludedRows = computed(() => {
    const selected = new Set(this.selection());
    return (this.preview()?.items ?? []).filter((row) => !selected.has(row));
  });
  // Saving needs the reviewed creditor to be the configured profile the server will check.
  protected readonly profileMatches = computed(() => {
    const result = this.preview();
    const profile = this.profile();
    return (
      !!result && !!profile && profile.version > 0 && result.profileVersion === profile.version
    );
  });
  protected readonly confirming = signal(false);
  protected readonly savingBatch = signal(false);
  protected readonly saveError = signal('');
  private pendingSave: { key: string; requestId: string } | null = null;
  private request = 0;

  constructor() {
    this.filters.valueChanges.subscribe(() => {
      this.preview.set(null);
      this.schedule.set(null);
      this.reviewing.set(null);
      this.confirming.set(false);
      this.error.set('');
    });
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        ++this.request;
        this.busy.set(false);
        this.reviewing.set(null);
        this.confirming.set(false);
        this.pendingSave = null;
        this.filters.reset();
        void this.loadProfile(community);
      });
    });
  }

  // Manual entry stays available while older clients and unconfigured communities need it.
  private async loadProfile(community: string) {
    const request = ++this.profileRequest;
    this.profile.set(null);
    try {
      const profile = await this.session.get<SepaSettingsState>(
        `/api/communities/${community}/sepa-settings`,
      );
      if (
        this.destroy.destroyed ||
        request !== this.profileRequest ||
        community !== this.communityId()
      )
        return;
      this.profile.set(profile);
      const control = this.filters.controls.creditorIdentifier;
      if (profile.creditorIdentifier && !control.value)
        control.setValue(profile.creditorIdentifier);
    } catch {
      // The preview still works with a manually entered creditor.
    }
  }

  protected configureCreditor() {
    this.navigation?.open('settings', this.communityId(), 'sepa');
  }

  // Bank terms are informative until the bank confirms them, so a failure never blocks the preview.
  private async loadSchedule(community: string, collectionDate: string) {
    const account = this.profile()?.bankAccountId;
    if (!account) return null;
    try {
      const view = await this.session.get<CollectionScheduleView>(
        `/api/communities/${community}/sepa-settings/schedules/${account}?${new URLSearchParams({ collectionDate })}`,
      );
      return view.terms ? view : null;
    } catch {
      return null;
    }
  }

  protected deadlineLabel(view: CollectionScheduleView) {
    const deadline = view.check?.deadline;
    if (!deadline || !view.terms) return '';
    const clock = communityClock(this.locale, view.terms.timeZoneId);
    return `${clock.formatter.format(new Date(deadline))} · ${clock.zone}`;
  }

  protected eur(value: string) {
    return money(cents(value));
  }

  protected eurCents(value: bigint) {
    return money(value);
  }

  protected key(row: BatchRow) {
    return `${row.kind}|${row.property}|${row.id}`;
  }

  protected include(row: BatchRow, checked: boolean) {
    const next = new Set(this.excluded());
    if (checked) next.delete(this.key(row));
    else next.add(this.key(row));
    this.excluded.set(next);
  }

  protected openBatch(batch: string) {
    this.navigation?.detail('sepa-batches', batch);
  }

  protected confirm() {
    if (!this.profileMatches() || !this.selection().length) return;
    this.saveError.set('');
    this.confirming.set(true);
  }

  // The request id survives retries of the same content, so a lost response never creates a second batch.
  protected async saveBatch() {
    const result = this.preview();
    if (!result || !this.profileMatches() || !this.selection().length || this.savingBatch()) return;
    const values = this.filters.getRawValue();
    const body = {
      creditorIdentifier: values.creditorIdentifier.trim().toUpperCase(),
      from: values.from,
      to: values.to,
      collectionDate: values.collectionDate,
      profileVersion: result.profileVersion,
      items: this.selection().map((row) => ({
        id: row.id,
        property: row.property,
        kind: row.kind,
        version: row.version,
        mandateId: row.mandateId,
        amount: row.amount,
        payerName: row.payerName,
      })),
    };
    const key = JSON.stringify(body);
    if (this.pendingSave?.key !== key) this.pendingSave = { key, requestId: crypto.randomUUID() };
    const community = this.communityId();
    this.savingBatch.set(true);
    this.saveError.set('');
    try {
      const batch = await this.session.post<SepaBatchDetail>(
        `/api/communities/${community}/sepa-batches`,
        { requestId: this.pendingSave.requestId, ...body },
      );
      if (this.destroy.destroyed || community !== this.communityId()) return;
      this.pendingSave = null;
      this.confirming.set(false);
      this.preview.set(null);
      this.saved.emit(batch.id);
      this.openBatch(batch.id);
    } catch (error) {
      if (this.destroy.destroyed || community !== this.communityId()) return;
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.pendingSave = null;
        this.confirming.set(false);
        this.preview.set(null);
        this.error.set(
          $localize`Els rebuts, els mandats o el creditor han canviat des de la revisió. No s’ha desat res. Torna a previsualitzar el lot i revisa’l abans de desar-lo.`,
        );
        void this.loadProfile(community);
      } else
        this.saveError.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar el lot. Pots tornar-ho a provar sense risc de duplicar-lo.`,
          ),
        );
    } finally {
      this.savingBatch.set(false);
    }
  }

  protected review(row: BatchRow) {
    this.reviewForm.reset();
    this.reviewError.set('');
    this.reviewing.set(row);
  }

  // Approval is recorded per return; a later return blocks the receipt again.
  protected async allowRecollection() {
    const row = this.reviewing();
    if (!row?.returnId || this.saving() || this.reviewForm.invalid) return;
    const community = this.communityId();
    this.saving.set(true);
    this.reviewError.set('');
    try {
      await this.session.post(
        `/api/communities/${community}/bank-returns/${row.returnId}/recollection`,
        { note: this.reviewForm.controls.note.value.trim() },
      );
      if (!this.destroy.destroyed && community === this.communityId()) {
        this.reviewing.set(null);
        await this.load();
      }
    } catch (error) {
      if (!this.destroy.destroyed && community === this.communityId())
        this.reviewError.set(
          apiErrorMessage(error, $localize`No s’ha pogut desar la revisió del retorn.`),
        );
    } finally {
      this.saving.set(false);
    }
  }

  protected async load() {
    if (this.filters.invalid || this.busy()) return;
    const values = this.filters.getRawValue();
    this.preview.set(null);
    this.confirming.set(false);
    this.error.set('');
    if (values.from > values.to || values.to > values.collectionDate) {
      this.error.set(
        $localize`Revisa el període. La data de cobrament ha de ser igual o posterior al final del període.`,
      );
      return;
    }
    const query = new URLSearchParams({
      ...values,
      creditorIdentifier: values.creditorIdentifier.trim().toUpperCase(),
    });
    const community = this.communityId();
    const request = ++this.request;
    this.busy.set(true);
    this.schedule.set(null);
    const schedule = this.loadSchedule(community, values.collectionDate);
    try {
      const result = await this.session.get<BatchPreview>(
        `/api/communities/${community}/sepa-batches/preview?${query}`,
      );
      const terms = await schedule;
      if (!this.destroy.destroyed && request === this.request && community === this.communityId()) {
        this.page.set(1);
        this.checks = new Map(
          result.items
            .filter((row) => !row.blocker && row.mandateId)
            .map((row) => [this.key(row), new FormControl(true, { nonNullable: true })]),
        );
        this.excluded.set(new Set());
        this.preview.set(result);
        this.schedule.set(terms);
      }
    } catch (error) {
      if (!this.destroy.destroyed && request === this.request && community === this.communityId())
        this.error.set(
          apiErrorMessage(error, $localize`No s’ha pogut preparar la previsualització del lot.`),
        );
    } finally {
      if (!this.destroy.destroyed && request === this.request) this.busy.set(false);
    }
  }
}
