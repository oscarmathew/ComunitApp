import { ZardCheckboxComponent } from './shared/checkbox';
import { downloadFile } from './shared/download-file';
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
import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
import { TablePager } from './shared/list-controls';
import { UI_IMPORTS } from './shared/ui-imports';

export interface SepaBatchSummary {
  id: string;
  state: 'Draft' | 'Generated' | 'Downloaded' | 'Cancelled';
  version: number;
  from: string;
  to: string;
  collectionDate: string;
  itemCount: number;
  total: string;
  createdAt: string;
}

export interface SepaBatchLine {
  id: string;
  property: string;
  kind: 'Ordinary' | 'Assessment';
  propertyName: string;
  version: number;
  payerName: string;
  mandateReference: string;
  maskedIban: string;
  amount: string;
  released: boolean;
  changed: boolean;
  concept?: string | null;
}

export interface SepaBatchDetail extends SepaBatchSummary {
  profileVersion: number;
  creditorName: string;
  creditorIdentifier: string;
  bankAccountName: string;
  maskedIban: string;
  cancellationReason: string | null;
  cancelledAt: string | null;
  items: SepaBatchLine[];
  profileChanged: boolean;
  sha256?: string | null;
}

@Component({
  selector: 'app-sepa-batches',
  imports: [ReactiveFormsModule, CivilDatePipe, TablePager, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './sepa-batches.html',
})
export class SepaBatches {
  readonly communityId = input.required<string>();
  readonly batchId = input('');
  readonly timeZone = input('');
  readonly open = output<string>();
  readonly back = output();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly locale = inject(LOCALE_ID);
  protected readonly batches = signal<SepaBatchSummary[] | null>(null);
  protected readonly detail = signal<SepaBatchDetail | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(25);
  protected readonly cancelling = signal(false);
  protected readonly cancelBusy = signal(false);
  protected readonly cancelError = signal('');
  protected readonly cancelForm = new FormGroup({
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000), Validators.pattern(/\S/)],
    }),
  });
  protected readonly cancelTitle = computed(() =>
    this.detail()?.state === 'Draft'
      ? $localize`Cancel·la l’esborrany`
      : $localize`Cancel·la el lot`,
  );
  protected readonly verified = new FormControl(false, { nonNullable: true });
  protected readonly notUploaded = new FormControl(false, { nonNullable: true });
  protected readonly fileBusy = signal(false);
  protected readonly ready = computed(() => {
    const batch = this.detail();
    return (
      batch &&
      !batch.profileChanged &&
      batch.items.length &&
      batch.items.every((l) => !l.changed && !l.released && l.concept)
    );
  });

  protected async file() {
    const batch = this.detail();
    if (
      !batch ||
      !this.ready() ||
      this.fileBusy() ||
      this.cancelling() ||
      batch.state === 'Cancelled'
    )
      return;
    if (batch.state === 'Draft' && !this.verified.value) return;
    const base = `/api/communities/${this.communityId()}/sepa-batches/${batch.id}`;
    const request = this.request;
    this.fileBusy.set(true);
    this.notice.set('');
    try {
      if (batch.state === 'Draft') {
        const result = await this.session.post<SepaBatchDetail>(base + '/generation', {
          version: batch.version,
          mandatesVerified: true,
          concepts: batch.items.map((l) => l.concept),
        });
        if (this.current(request)) this.detail.set(result);
      } else {
        const blob = await this.session.postDownload(base + '/downloads');
        if (!this.current(request)) return;
        downloadFile(blob, `sepa-${batch.id}.xml`);
        this.reload();
      }
    } catch {
      if (!this.current(request)) return;
      this.reload();
      this.notice.set(
        $localize`No s’ha pogut completar l’operació. Revisa l’estat del lot, la data de cobrament, les dades bancàries i els mandats abans de tornar-ho a provar.`,
      );
    } finally {
      this.fileBusy.set(false);
    }
  }
  protected readonly changedCount = computed(
    () => this.detail()?.items.filter((line) => line.changed).length ?? 0,
  );
  private request = 0;

  constructor() {
    effect(() => {
      const community = this.communityId();
      const batch = this.batchId();
      untracked(() => {
        this.cancelling.set(false);
        this.notice.set('');
        void this.load(community, batch);
      });
    });
  }

  protected eur(value: string) {
    return money(cents(value));
  }

  protected recorded(value: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(value));
  }

  protected cancelDescription(batch: SepaBatchDetail) {
    return $localize`${batch.itemCount}:count: ordres · ${this.eur(batch.total)}:total:`;
  }

  protected reload() {
    void this.load(this.communityId(), this.batchId());
  }

  private async load(community: string, batch: string) {
    const request = ++this.request;
    this.verified.reset();
    this.loading.set(true);
    this.error.set('');
    this.batches.set(null);
    this.detail.set(null);
    this.page.set(1);
    const base = `/api/communities/${community}/sepa-batches`;
    try {
      if (batch) {
        const result = await this.session.get<SepaBatchDetail>(`${base}/${batch}`);
        if (this.current(request)) this.detail.set(result);
      } else {
        const result = await this.session.get<SepaBatchSummary[]>(base);
        if (this.current(request)) this.batches.set(result);
      }
    } catch (error) {
      if (!this.current(request)) return;
      this.error.set(
        error instanceof HttpErrorResponse && error.status === 404
          ? $localize`No s’ha trobat el lot SEPA.`
          : batch
            ? $localize`No s’ha pogut carregar el lot SEPA.`
            : $localize`No s’han pogut carregar els lots SEPA.`,
      );
    } finally {
      if (this.current(request)) this.loading.set(false);
    }
  }

  private current(request: number) {
    return !this.destroy.destroyed && request === this.request;
  }

  protected startCancel() {
    this.notUploaded.reset();
    this.cancelForm.reset();
    this.cancelError.set('');
    this.cancelling.set(true);
  }

  // The server keeps the lines and the history; cancelling only releases the receipts.
  protected async cancel() {
    const batch = this.detail();
    if (
      !batch ||
      batch.state === 'Cancelled' ||
      (batch.state !== 'Draft' && !this.notUploaded.value) ||
      this.fileBusy() ||
      this.cancelBusy() ||
      this.cancelForm.invalid
    )
      return;
    const community = this.communityId();
    const request = this.request;
    this.cancelBusy.set(true);
    this.cancelError.set('');
    try {
      const result = await this.session.post<SepaBatchDetail>(
        `/api/communities/${community}/sepa-batches/${batch.id}/cancellations`,
        {
          version: batch.version,
          reason: this.cancelForm.controls.reason.value.trim(),
          ...(batch.state === 'Draft' ? {} : { confirmedNotUploaded: true }),
        },
      );
      if (!this.current(request)) return;
      this.cancelling.set(false);
      this.detail.set(result);
      this.notice.set(
        batch.state !== 'Draft'
          ? $localize`Lot cancel·lat. Destrueix totes les còpies de l’XML.`
          : $localize`S’ha cancel·lat l’esborrany i s’han alliberat els rebuts.`,
      );
    } catch (error) {
      if (!this.current(request)) return;
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.cancelling.set(false);
        this.reload();
        this.notice.set(
          $localize`El lot ha canviat mentre el revisaves. S’ha recarregat el detall; comprova’l abans de continuar.`,
        );
      } else
        this.cancelError.set(apiErrorMessage(error, $localize`No s’ha pogut cancel·lar el lot.`));
    } finally {
      this.cancelBusy.set(false);
    }
  }
}
