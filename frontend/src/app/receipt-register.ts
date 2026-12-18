import { Component, DestroyRef, inject, input, LOCALE_ID, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideDownload, lucideEye } from '@ng-icons/lucide';
import { SepaBatchPreview } from './sepa-batch-preview';
import { OrdinaryChanges } from './ordinary-changes';
import { ReceiptAccounts } from './receipt-accounts';
import { SessionService } from './session.service';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { TableView, PageWindow } from './shared/table-view';
import { communityClock } from './shared/community-clock';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { downloadFile } from './shared/download-file';

interface Receipt {
  id: string;
  property: string;
  propertyName: string;
  payerName: string;
  dueDate: string;
  reference: string | null;
  kind: 'Ordinary' | 'Assessment';
  amount: string;
  remaining: string;
  overdue: boolean;
  returned: boolean;
}
interface Report extends PageWindow<Receipt> {
  count: number;
  asOf: string;
  paid: string;
  issued: string;
  remaining: string;
  overdue: string;
  returned: string;
}
interface Movement {
  date: string;
  action: 'payment' | 'return' | 'reversal' | 'cancelReturn';
  reason: string | null;
  amount: string;
  recordedAt: string;
}

@Component({
  selector: 'app-receipt-register',
  imports: [
    SepaBatchPreview,
    OrdinaryChanges,
    ReceiptAccounts,
    ReactiveFormsModule,
    NgIcon,
    CivilDatePipe,
    ...UI_IMPORTS,
    ...LIST_IMPORTS,
  ],
  viewProviders: [provideIcons({ lucideEye, lucideDownload })],
  templateUrl: './receipt-register.html',
})
export class ReceiptRegister implements OnInit {
  readonly communityId = input.required<string>();
  protected readonly preparingSepa = signal(false);
  protected readonly manageReceipt = signal<string | null>(null);
  protected readonly regularising = signal(false);
  readonly timeZone = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly locale = inject(LOCALE_ID);
  protected readonly filters = inject(FormBuilder).nonNullable.group({
    search: '',
    kind: '',
    status: '',
    from: '',
    to: '',
  });
  protected readonly table = new TableView('dueDate', true);
  protected readonly options = [
    { value: 'dueDate', label: $localize`Venciment` },
    { value: 'property', label: $localize`Finca` },
    { value: 'amount', label: $localize`Emès` },
    { value: 'remaining', label: $localize`Pendent` },
  ];
  protected readonly actions = {
    payment: $localize`Cobrament`,
    return: $localize`Devolució`,
    reversal: $localize`Cobrament anul·lat`,
    cancelReturn: $localize`Devolució anul·lada`,
  };
  protected readonly report = signal<Report | null>(null);
  protected readonly selected = signal<Receipt | null>(null);
  protected readonly history = signal<Movement[] | null>(null);
  protected readonly historyFailed = signal(false);
  protected readonly loading = signal(false);
  protected readonly downloading = signal(false);
  protected readonly error = signal('');
  private request = 0;
  private historyRequest = 0;
  private applied = '';
  private get base() {
    return '/api/communities/' + this.communityId() + '/receipts';
  }
  protected eur(value: string) {
    return money(cents(value));
  }
  protected paid(row: Receipt) {
    return money(cents(row.amount) - cents(row.remaining));
  }
  protected recorded(value: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(value));
  }
  protected percent(report: Report) {
    const issued = cents(report.issued);
    if (!issued) return 0;
    const paid = cents(report.paid);
    const rounded = Number((paid * 1000n + issued / 2n) / issued) / 10;
    return paid < issued ? Math.min(99.9, rounded) : 100;
  }
  ngOnInit() {
    void this.load(1);
  }
  protected apply(reset = false) {
    if (reset) this.filters.reset();
    const values = this.filters.getRawValue();
    if (values.from && values.to && values.from > values.to) {
      this.error.set($localize`La data inicial ha de ser anterior o igual a la final.`);
      return;
    }
    const query = new URLSearchParams();
    for (const [key, value] of Object.entries(values))
      if (value.trim()) query.set(key, value.trim());
    this.applied = query.toString();
    this.filters.markAsPristine();
    void this.load(1);
  }
  protected sort(by: string, descending: boolean) {
    this.table.sortBy.set(by);
    this.table.descending.set(descending);
    void this.load(1);
  }
  protected resize(size: number) {
    this.table.preferences.setTablePageSize(size);
    void this.load(1);
  }
  private query() {
    const params = new URLSearchParams(this.applied);
    params.set('sortBy', this.table.sortBy());
    params.set('descending', String(this.table.descending()));
    return '?' + params.toString();
  }
  protected async load(page: number) {
    const id = ++this.request;
    this.error.set('');
    this.loading.set(true);
    this.report.set(null);
    this.downloading.set(false);
    try {
      const data = await this.session.get<Report>(
        this.base +
          this.query() +
          '&page=' +
          page +
          '&pageSize=' +
          this.table.preferences.tablePageSize(),
      );
      if (id === this.request && !this.destroy.destroyed) this.report.set(data);
    } catch {
      if (id === this.request)
        this.error.set($localize`No s’han pogut carregar els rebuts. Torna a aplicar els filtres.`);
    } finally {
      if (id === this.request) this.loading.set(false);
    }
  }
  protected async download() {
    const data = this.report();
    if (!data?.count || data.count > 5000 || this.downloading() || this.filters.dirty) return;
    const id = this.request;
    this.downloading.set(true);
    this.error.set('');
    try {
      const file = await this.session.download(this.base + '/export' + this.query());
      if (!this.destroy.destroyed && id === this.request)
        downloadFile(file, 'comunitapp-rebuts.csv');
    } catch {
      if (id === this.request)
        this.error.set($localize`No s’ha pogut exportar. Actualitza la cerca i torna-ho a provar.`);
    } finally {
      if (id === this.request) this.downloading.set(false);
    }
  }
  protected async open(row: Receipt) {
    const request = ++this.historyRequest;
    this.selected.set(row);
    this.history.set(null);
    this.historyFailed.set(false);
    try {
      const events = await this.session.get<Movement[]>(
        [this.base, row.kind, row.property, row.id, 'history'].join('/'),
      );
      if (request === this.historyRequest) this.history.set(events);
    } catch {
      if (request === this.historyRequest) this.historyFailed.set(true);
    }
  }
}
