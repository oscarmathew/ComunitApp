import {
  SepaOrder,
  orderStatus,
  orderResult,
  type OrderResult,
  type Order,
  type OrderInput,
} from './sepa-order';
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

const resultFilters = {
  All: $localize`Totes`,
  Pending: $localize`Pendents`,
  Paid: $localize`Cobrades`,
  Incidents: $localize`Incidències`,
  Rejected: $localize`Rebutjades`,
  Cancelled: $localize`Cancel·lades`,
  Review: $localize`Retorns per revisar`,
  Returned: $localize`Retorns revisats`,
  Reversed: $localize`Imputacions anul·lades`,
};
type ResultFilter = keyof typeof resultFilters;

function matchesResult(result: OrderResult, filter: ResultFilter) {
  if (filter === 'Incidents') return result !== 'Paid' && result !== 'Pending';
  return filter === 'All' || result === filter;
}

type BankState = 'Uploaded' | 'PendingApproval' | 'Submitted';
interface BankEvent {
  state: BankState;
  version: number;
  bankDate: string;
  reference: string;
  evidence: string;
  recordedAt: string;
  actor: string;
}

type ClosureStatus = 'Open' | 'Ready' | 'Closed' | 'Review';
interface ClosureReview {
  status: ClosureStatus;
  revision: string;
  canClose: boolean;
  history: { revision: string; actor: string; recordedAt: string }[];
}

export interface SepaBatchSummary {
  closureStatus?: ClosureStatus | null;
  id: string;
  state: 'Draft' | 'Generated' | 'Downloaded' | 'Cancelled' | BankState;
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
  issue?: 'account' | 'amount' | 'holder' | null;
  concept?: string | null;
  order?: Order | null;
  debtorName?: string | null;
  holderVersion?: number | null;
  debtorReconstructed?: boolean;
}

export interface SepaBatchDetail extends SepaBatchSummary {
  bankEvents?: BankEvent[];
  closure?: ClosureReview | null;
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
  imports: [
    ReactiveFormsModule,
    CivilDatePipe,
    TablePager,
    SepaOrder,
    ZardCheckboxComponent,
    ...UI_IMPORTS,
  ],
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
  protected readonly bankForm = new FormGroup({
    state: new FormControl<BankState | ''>('', {
      nonNullable: true,
      validators: Validators.required,
    }),
    bankDate: new FormControl('', { nonNullable: true, validators: Validators.required }),
    reference: new FormControl('', {
      nonNullable: true,
      validators: [Validators.pattern(/\S/), Validators.required, Validators.maxLength(140)],
    }),
    evidence: new FormControl('', {
      nonNullable: true,
      validators: [Validators.pattern(/\S/), Validators.required, Validators.maxLength(250)],
    }),
    confirmed: new FormControl(false, { nonNullable: true, validators: Validators.requiredTrue }),
  });
  protected readonly bankLabels = {
    Uploaded: $localize`Pujat al banc`,
    PendingApproval: $localize`Pendent d’autoritzacions`,
    Submitted: $localize`Presentació confirmada`,
  };
  protected readonly bankSteps = computed<BankState[]>(() => {
    switch (this.detail()?.state) {
      case 'Downloaded':
        return ['Uploaded', 'PendingApproval', 'Submitted'];
      case 'Uploaded':
        return ['PendingApproval', 'Submitted'];
      case 'PendingApproval':
        return ['Submitted'];
      default:
        return [];
    }
  });
  protected readonly atBank = computed(() => {
    const state = this.detail()?.state;
    return state === 'Uploaded' || state === 'PendingApproval' || state === 'Submitted';
  });
  protected readonly bankError = signal('');
  protected async recordBankEvent() {
    const batch = this.detail();
    const { state, bankDate, reference, evidence } = this.bankForm.getRawValue();
    if (
      !batch ||
      !state ||
      !this.bankSteps().includes(state) ||
      this.bankForm.invalid ||
      this.fileBusy() ||
      this.cancelling()
    )
      return;
    const request = this.request;
    this.fileBusy.set(true);
    this.bankError.set('');
    this.notice.set('');
    try {
      const updated = await this.session.post<SepaBatchDetail>(
        `/api/communities/${this.communityId()}/sepa-batches/${batch.id}/bank-events`,
        {
          version: batch.version,
          state,
          bankDate,
          reference: reference.trim(),
          evidence: evidence.trim(),
        },
      );
      if (!this.current(request)) return;
      this.closeConfirmed.reset();
      this.detail.set(updated);
      this.bankForm.reset();
      this.notice.set($localize`Registre bancari desat. Els rebuts continuen reservats.`);
    } catch (error) {
      if (!this.current(request)) return;
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.reload();
        this.notice.set($localize`L’estat del lot ha canviat. Revisa l’historial bancari.`);
      } else {
        this.bankError.set(
          error instanceof HttpErrorResponse && error.status === 400
            ? $localize`Revisa les referències i la data. Ha de ser entre la generació o l’últim registre i avui.`
            : $localize`No s’ha pogut registrar l’estat bancari. Revisa el lot abans de tornar-ho a provar.`,
        );
      }
    } finally {
      this.fileBusy.set(false);
    }
  }
  protected readonly orderStatus = orderStatus;
  protected readonly filter = signal<ResultFilter>('All');
  private readonly results = computed(() =>
    (this.detail()?.items ?? []).map((line) => ({ line, result: orderResult(line.order) })),
  );
  protected readonly totals = computed(() => {
    const rows = this.results();
    return (Object.keys(resultFilters) as ResultFilter[])
      .map((key) => {
        let count = 0,
          amount = 0n;
        for (const row of rows) {
          if (!matchesResult(row.result, key)) continue;
          count++;
          amount += cents(row.line.amount);
        }
        return { key, label: resultFilters[key], count, amount: money(amount) };
      })
      .filter(
        (t) => t.count || ['All', 'Pending', 'Paid', 'Incidents', this.filter()].includes(t.key),
      );
  });
  protected readonly filtered = computed(() =>
    this.results()
      .filter((row) => matchesResult(row.result, this.filter()))
      .map((row) => row.line),
  );
  protected readonly visible = computed(() =>
    this.filtered().slice((this.page() - 1) * this.pageSize(), this.page() * this.pageSize()),
  );
  protected filterBy(key: ResultFilter) {
    this.filter.set(key);
    this.page.set(1);
  }
  protected readonly selected = signal<SepaBatchLine | null>(null);
  protected readonly orderError = signal('');
  protected reviewOrder(line: SepaBatchLine) {
    this.orderError.set('');
    this.selected.set(line);
  }
  protected async saveOrder(input: OrderInput) {
    const batch = this.detail();
    const order = this.selected()?.order;
    if (!batch || !order || this.fileBusy()) return;
    const request = this.request;
    this.fileBusy.set(true);
    this.orderError.set('');
    this.notice.set('');
    try {
      const updated = await this.session.post<SepaBatchDetail>(
        `/api/communities/${this.communityId()}/sepa-batches/${batch.id}/orders/${order.endToEndId}/events`,
        { ...input, batchVersion: batch.version },
      );
      if (!this.current(request)) return;
      this.selected.set(null);
      this.closeConfirmed.reset();
      this.detail.set(updated);
      if (!this.visible().length)
        this.page.set(Math.max(1, Math.ceil(this.filtered().length / this.pageSize())));
      this.notice.set($localize`Resultat de l’ordre desat.`);
    } catch (error) {
      if (!this.current(request)) return;
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.reload();
        this.notice.set(
          $localize`Revisa el resultat, la imputació i les reserves d’altres lots. S’ha recarregat el detall.`,
        );
      } else
        this.orderError.set(
          $localize`No s’ha pogut desar el resultat. Revisa les dades i el justificant.`,
        );
    } finally {
      this.fileBusy.set(false);
    }
  }
  protected readonly closureLabels = {
    Open: $localize`Ordres per resoldre`,
    Ready: $localize`A punt per tancar`,
    Closed: $localize`Remesa tancada`,
    Review: $localize`Cal tornar a revisar`,
  };
  protected readonly closeConfirmed = new FormControl(false, { nonNullable: true });
  protected async closeBatch() {
    const batch = this.detail();
    if (
      !batch?.closure?.canClose ||
      !this.closeConfirmed.value ||
      this.fileBusy() ||
      this.selected()
    )
      return;
    const request = this.request;
    this.fileBusy.set(true);
    this.notice.set('');
    try {
      const updated = await this.session.post<SepaBatchDetail>(
        `/api/communities/${this.communityId()}/sepa-batches/${batch.id}/closures`,
        { revision: batch.closure.revision, confirmed: true },
      );
      if (!this.current(request)) return;
      this.closeConfirmed.reset();
      this.detail.set(updated);
      this.notice.set($localize`Tancament registrat. Els saldos i les reserves es mantenen.`);
    } catch (error) {
      if (!this.current(request)) return;
      this.reload();
      this.notice.set(
        error instanceof HttpErrorResponse && error.status === 409
          ? $localize`La remesa ha canviat. Revisa els resultats actualitzats abans de tancar.`
          : $localize`No s’ha pogut confirmar el tancament. Comprova l’historial abans de tornar-ho a provar.`,
      );
    } finally {
      this.fileBusy.set(false);
    }
  }
  protected readonly fileBusy = signal(false);
  protected readonly ready = computed(() => {
    const batch = this.detail();
    return (
      batch &&
      !batch.profileChanged &&
      batch.items.length &&
      batch.items.every(
        (l) =>
          !l.changed && !l.released && !l.issue && l.concept && l.debtorName && l.holderVersion,
      )
    );
  });

  protected async file() {
    const batch = this.detail();
    if (
      !batch ||
      !this.ready() ||
      this.fileBusy() ||
      this.cancelling() ||
      this.atBank() ||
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
          holderVersions: batch.items.map((l) => l.holderVersion),
        });
        if (this.current(request)) this.detail.set(result);
      } else {
        const blob = await this.session.postDownload(base + '/downloads');
        if (!this.current(request)) return;
        downloadFile(blob, `sepa-${batch.id}.xml`);
        this.reload();
      }
    } catch (error) {
      if (!this.current(request)) return;
      this.reload();
      this.notice.set(
        batch.state === 'Draft' && error instanceof HttpErrorResponse && error.status === 409
          ? $localize`El lot ha canviat des de la revisió (titulars, conceptes, imports o mandats). Revisa’l de nou abans de generar el fitxer.`
          : $localize`No s’ha pogut completar l’operació. Revisa l’estat del lot, la data de cobrament, les dades bancàries i els mandats abans de tornar-ho a provar.`,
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
    this.bankForm.reset();
    this.bankError.set('');
    this.selected.set(null);
    this.closeConfirmed.reset();
    this.verified.reset();
    this.loading.set(true);
    this.error.set('');
    this.batches.set(null);
    this.filter.set('All');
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
      this.atBank() ||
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
