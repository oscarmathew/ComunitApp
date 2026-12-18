import { OtherIncomes } from './other-incomes';
import { SupplierCredits, type SupplierCreditEntry } from './supplier-credits';
import { ReceiptRegister } from './receipt-register';
import { SepaBatches } from './sepa-batches';
import { StatementGroups } from './statement-groups';
import { ExpenseCorrections, type Correction } from './expense-corrections';
import { BankReturn } from './bank-return';
import { FinanceDashboard } from './finance-dashboard';
import { Treasury } from './treasury';
import { OutstandingReceipts } from './outstanding-receipts';
import { ReceiptMatches, type ExpensePayment } from './receipt-matches';
import { ExpenseReport } from './expense-report';
import { StatementImportProfiles } from './statement-import-profiles';
import {
  STATEMENT_TEMPLATE_CSV,
  STATEMENT_TEMPLATE_FILE,
  STATEMENT_TEMPLATE_MAPPING,
  StatementLayoutSuggestion,
  StatementMapping,
} from './statement-mapping';
import { downloadFile } from './shared/download-file';
import { statementRowError } from './shared/statement-row-errors';
import { ZardCheckboxComponent } from './shared/checkbox';
import { NgTemplateOutlet } from '@angular/common';
/// <reference types="@angular/localize" />
import {
  Component,
  DestroyRef,
  LOCALE_ID,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEye, lucideStar, lucideTrash2 } from '@ng-icons/lucide';
import { AppNavigation } from './app-navigation';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { ExpenseCategories } from './expense-categories';
import { AssessmentPreviewComponent } from './assessment-preview';
import { DuesPreview } from './dues-preview';
import { BudgetPreview } from './budget-preview';
import { AllocationRules } from './allocation-rules';
import { UI_IMPORTS } from './shared/ui-imports';
import { ZardTabGroupComponent, ZardTabsImports } from './shared/tabs';
import { LIST_IMPORTS } from './shared/list-controls';
import { PageWindow, TableView } from './shared/table-view';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';
interface Expense {
  canCorrect?: boolean;
  canClassify?: boolean;
  classifications?: Correction[];
  previous?: Correction;
  correction?: Correction;
  remaining: string;
  payments?: ExpensePayment[];
  supplierCredits?: SupplierCreditEntry[];
  statementLinks?: {
    batch: string;
    row: string;
    date: string;
    account: string;
    rowNumber: number;
  }[];
  id: string;
  categoryId: string;
  categoryName: string;
  date: string;
  description: string;
  amount: string;
  currency: string;
  origin: string;
  createdAt: string;
}
interface Account {
  id: string;
  name: string;
  currency: string;
  isPreferred: boolean;
}
interface Batch {
  id: string;
  accountId: string;
  accountName: string;
  createdAt: string;
  rowCount: number;
  pendingCount: number;
  invalidCount: number;
  canDelete: boolean;
}
interface Review {
  id: string;
  rowNumber: number;
  date: string | null;
  valueDate: string | null;
  description: string;
  amount: string | null;
  reference: string | null;
  emitter?: string | null;
  errors: string[];
  status: string;
  expenseId: string | null;
  version: number;
  note: string | null;
  candidates: Expense[];
  similarRows: { batchId: string; rowId: string; status: string; expenseId: string | null }[];
  moreCandidates: boolean;
  possibleMatch: boolean;
  canMatchReceipts?: boolean;
  categorySuggestion?: { id: string; name: string; source: 'Rule' | 'History' } | null;
}
interface Choice {
  id: string;
  name: string;
}
@Component({
  selector: 'app-expense-workspace',
  imports: [
    NgTemplateOutlet,
    ExpenseReport,
    ExpenseCorrections,
    StatementGroups,
    SupplierCredits,
    OtherIncomes,
    ReceiptMatches,
    BankReturn,
    ReceiptRegister,
    SepaBatches,
    OutstandingReceipts,
    Treasury,
    FinanceDashboard,
    StatementImportProfiles,
    ZardCheckboxComponent,
    ReactiveFormsModule,
    NgIcon,
    CivilDatePipe,
    ExpenseCategories,
    AllocationRules,
    AssessmentPreviewComponent,
    BudgetPreview,
    DuesPreview,
    ...UI_IMPORTS,
    ...ZardTabsImports,
    ...LIST_IMPORTS,
  ],
  viewProviders: [provideIcons({ lucideEye, lucideStar, lucideTrash2 })],
  templateUrl: './expense-workspace.html',
})
export class ExpenseWorkspace {
  readonly communityId = input.required<string>();
  readonly communityName = input('');
  readonly timeZone = input('UTC');
  private readonly session = inject(SessionService);
  private readonly history = inject(AppNavigation, { optional: true });
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly view = signal('list');
  protected readonly record = signal('');
  protected readonly panel = signal('');
  protected readonly table = new TableView('date', true);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly expenses = signal<Expense[]>([]);
  protected readonly accounts = signal<Account[]>([]);
  protected readonly batches = signal<Batch[]>([]);
  protected readonly rows = signal<Review[]>([]);
  protected readonly expense = signal<Expense | null>(null);
  protected readonly batch = signal<Batch | null>(null);
  protected readonly deleting = signal<Batch | null>(null);
  protected readonly creditRow = signal('');
  protected readonly incomeRow = signal('');
  protected readonly row = signal<Review | null>(null);
  protected readonly lookupRows = signal<Choice[]>([]);
  protected readonly lookupPage = signal(1);
  protected readonly lookupNext = signal(false);
  protected readonly lookupLoading = signal(false);
  protected readonly lookupSearch = new FormControl('', { nonNullable: true });
  protected readonly lookupForm = new FormGroup({ search: this.lookupSearch });
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly searchForm = new FormGroup({ search: this.search });
  protected readonly expenseForm = new FormGroup({
    date: new FormControl('', { nonNullable: true, validators: Validators.required }),
    description: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
    amount: new FormControl('', {
      nonNullable: true,
      validators: [
        Validators.required,
        Validators.pattern(/^(?=.*[1-9])[0-9]{1,26}([.,][0-9]{1,2})?$/),
      ],
    }),
    categoryId: new FormControl('', { nonNullable: true, validators: Validators.required }),
  });
  protected readonly accountForm = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
  });
  protected readonly mapping = new FormGroup({
    accountId: new FormControl('', { nonNullable: true, validators: Validators.required }),
    delimiter: new FormControl(';', { nonNullable: true }),
    dateFormat: new FormControl('dd/MM/yyyy', { nonNullable: true }),
    decimal: new FormControl(',', { nonNullable: true }),
    date: new FormControl(1, {
      nonNullable: true,
      validators: [Validators.min(1), Validators.max(100)],
    }),
    description: new FormControl(2, {
      nonNullable: true,
      validators: [Validators.min(1), Validators.max(100)],
    }),
    layout: new FormControl('signed', { nonNullable: true }),
    amount: new FormControl(3, {
      nonNullable: true,
      validators: [Validators.min(1), Validators.max(100)],
    }),
    debit: new FormControl(3, { nonNullable: true }),
    credit: new FormControl(4, { nonNullable: true }),
    reference: new FormControl<number | null>(null),
    emitter: new FormControl<number | null>(null),
    valueDate: new FormControl<number | null>(null),
    currency: new FormControl<number | null>(null),
    negative: new FormControl(true, { nonNullable: true }),
    header: new FormControl(true, { nonNullable: true }),
    skip: new FormControl(0, {
      nonNullable: true,
      validators: [Validators.min(0), Validators.max(1000)],
    }),
    eur: new FormControl(false, { nonNullable: true, validators: Validators.requiredTrue }),
  });
  protected readonly reviewForm = new FormGroup({
    action: new FormControl('', { nonNullable: true, validators: Validators.required }),
    categoryId: new FormControl('', { nonNullable: true }),
    expenseId: new FormControl('', { nonNullable: true }),
    acknowledge: new FormControl(false, { nonNullable: true }),
    rememberCategory: new FormControl(false, { nonNullable: true }),
    note: new FormControl('', { nonNullable: true, validators: Validators.maxLength(1000) }),
  });
  protected readonly selectedFile = signal<File | null>(null);
  protected readonly isWorkbook = computed(
    () => this.selectedFile()?.name.toLowerCase().endsWith('.xlsx') ?? false,
  );
  protected readonly workbookSheets = signal<{ id: string; name: string }[]>([]);
  protected readonly workbookLoading = signal(false);
  protected readonly workbookMessage = signal('');
  protected readonly worksheet = new FormControl('', {
    nonNullable: true,
    validators: Validators.required,
  });
  private workbookRequest = 0;
  protected readonly layoutSuggestion = signal<StatementLayoutSuggestion | null>(null);
  protected readonly layoutBusy = signal(false);
  protected readonly layoutMessage = signal('');
  private layoutRequest = 0;
  private profileApplied = false;
  protected readonly categoriesView = computed(
    () => this.view() === 'categories' || this.view().startsWith('category-'),
  );
  protected readonly economyTabs = [
    { id: 'dashboard', label: $localize`Visió general` },
    { id: 'list', label: $localize`Despeses` },
    { id: 'budget', label: $localize`Pressupost` },
    { id: 'dues', label: $localize`Quotes` },
    { id: 'assessments', label: $localize`Derrames` },
    { id: 'receipts', label: $localize`Rebuts` },
    { id: 'imports', label: $localize`Banc` },
    { id: 'allocations', label: $localize`Regles` },
  ] as const;
  protected readonly budgetViews = [
    { id: 'tracking', label: $localize`Seguiment` },
    { id: 'planning', label: $localize`Planificació` },
    { id: 'history', label: $localize`Historial` },
  ] as const;
  protected readonly bankViews = [
    { id: 'imports', label: $localize`Extractes` },
    { id: 'import-groups', label: $localize`Per grups` },
    { id: 'treasury', label: $localize`Tresoreria` },
    { id: 'outstanding', label: $localize`Impagats` },
    { id: 'accounts', label: $localize`Comptes bancaris` },
  ] as const;
  protected readonly receiptViews = [
    { id: 'receipts', label: $localize`Rebuts emesos` },
    { id: 'sepa-batches', label: $localize`Lots SEPA` },
  ] as const;
  protected readonly expenseViews = [
    { id: 'list', label: $localize`Registre` },
    { id: 'expense-report', label: $localize`Resum` },
    { id: 'categories', label: $localize`Categories` },
  ] as const;
  protected readonly economyTab = computed(() => {
    const view = this.view();
    if (
      view === 'receipts' ||
      view === 'dashboard' ||
      view === 'budget' ||
      view === 'dues' ||
      view === 'assessments' ||
      view === 'allocations'
    )
      return view;
    if (view === 'sepa-batches') return 'receipts';
    if (
      view === 'treasury' ||
      view === 'outstanding' ||
      view === 'imports' ||
      view.startsWith('import-') ||
      view === 'accounts' ||
      view === 'account-create'
    )
      return 'imports';
    return 'list';
  });
  protected readonly secondaryGroup = viewChild<ZardTabGroupComponent>('secondaryTabs');
  protected readonly secondaryViews = computed(() => {
    switch (this.economyTab()) {
      case 'list':
        return this.expenseViews;
      case 'budget':
        return this.budgetViews;
      case 'imports':
        return this.bankViews;
      case 'receipts':
        return this.receiptViews;
      default:
        return [];
    }
  });
  protected readonly secondaryTabIndex = computed(() =>
    this.secondaryViews().findIndex((entry) => entry.id === this.subview()),
  );
  protected selectSecondaryTab(index: number) {
    const id = this.secondaryViews()[index]?.id;
    if (this.view() === 'budget') {
      if (id) this.go('budget', id === 'tracking' ? '' : id);
    } else if (id && (id !== this.view() || (id === 'sepa-batches' && this.record()))) this.go(id);
  }
  protected readonly subview = computed(() => {
    const view = this.view();
    if (view === 'budget') {
      const record = this.record();
      return record === 'planning' || record === 'history' ? record : 'tracking';
    }
    if (view === 'treasury' || view === 'outstanding' || view === 'import-groups') return view;
    if (view === 'receipts' || view === 'sepa-batches') return view;
    if (this.categoriesView()) return 'categories';
    if (view === 'accounts' || view === 'account-create') return 'accounts';
    if (this.economyTab() === 'imports') return 'imports';
    return view === 'expense-report' ? view : 'list';
  });
  protected readonly sortOptions = computed(() =>
    this.view() === 'accounts'
      ? [{ value: 'name', label: $localize`Nom` }]
      : [
          { value: 'date', label: $localize`Data` },
          { value: 'description', label: $localize`Concepte` },
          { value: 'amount', label: $localize`Import` },
        ],
  );
  protected readonly count = computed(() =>
    this.view() === 'accounts'
      ? this.accounts().length
      : this.view() === 'imports'
        ? this.batches().length
        : this.view() === 'import-review'
          ? this.rows().length
          : this.expenses().length,
  );
  protected readonly canCreateRow = computed(() => {
    const r = this.row();
    return (
      !!r && r.errors.length === 0 && !!r.amount && r.amount.startsWith('-') && r.amount !== '-0'
    );
  });
  private context = '';
  private routeKey = '';
  private request = 0;
  private lookupRequest = 0;
  private appliedSearch = '';
  private requestId = '';
  private resumedBatch = '';
  private deletedNotice = false;
  protected readonly economyTabLabel = $localize`Pestanyes d’economia`;
  protected readonly markPreferredLabel = $localize`Marca com a compte preferit`;
  protected readonly unmarkPreferredLabel = $localize`Treu com a compte preferit`;
  protected readonly economyTabIndex = computed(() =>
    this.economyTabs.findIndex((tab) => tab.id === this.economyTab()),
  );
  protected selectEconomyTab(index: number) {
    const id = this.economyTabs[index]?.id;
    if (id && id !== this.view()) this.go(id);
  }
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.request++;
      this.lookupRequest++;
      this.workbookRequest++;
    });
    effect(() => {
      const community = this.communityId();
      const route = this.history?.state();
      untracked(() => {
        if (this.context !== community) {
          this.context = community;
          this.expenses.set([]);
          this.accounts.set([]);
          this.batches.set([]);
          this.rows.set([]);
          this.lookupRows.set([]);
          this.request++;
          this.lookupRequest++;
          this.selectedFile.set(null);
          this.clearWorkbook();
          this.clearSuggestion();
          this.profileApplied = false;
          this.mapping.reset({
            accountId: '',
            delimiter: ';',
            dateFormat: 'dd/MM/yyyy',
            decimal: ',',
            date: 1,
            description: 2,
            layout: 'signed',
            amount: 3,
            debit: 3,
            credit: 4,
            reference: null,
            emitter: null,
            valueDate: null,
            currency: null,
            negative: true,
            header: true,
            skip: 0,
            eur: false,
          });
          this.routeKey = '';
        }
        if (route && route.section === 'economy' && route.community === community)
          this.apply(route.view, route.record, route.panel);
        else if (!route) this.apply('list', '', '');
      });
    });
  }
  private key() {
    return `${this.context}|${this.view()}|${this.record()}|${this.panel()}`;
  }
  protected base() {
    return '/api/communities/' + this.communityId();
  }
  protected go(view: string, record = '', replace = false) {
    if (this.history) this.history.detail(view, record, replace);
    else this.apply(view, record, '');
  }
  protected back(view = 'list', record = '') {
    if (this.history) this.history.up(view, record);
    else this.apply(view, record, '');
  }
  protected openMovement(batch: string, row: string) {
    if (this.history) this.history.statementRow(batch, row);
    else this.apply('import-review', batch, row);
  }
  protected openRow(row: Review) {
    if (this.history) this.history.panel(row.id);
    else this.apply('import-review', this.record(), row.id);
  }
  private apply(view: string, record: string, panel: string) {
    const legacy: Record<string, string> = {
      create: 'category-create',
      edit: 'category-edit',
      history: 'category-history',
    };
    if (legacy[view]) {
      this.go(legacy[view], record, true);
      return;
    }
    const allowed = [
      'dashboard',
      'list',
      'expense-report',
      'expense-create',
      'expense-view',
      'accounts',
      'account-create',
      'imports',
      'receipts',
      'sepa-batches',
      'outstanding',
      'treasury',
      'import-upload',
      'import-review',
      'import-groups',
      'categories',
      'category-create',
      'category-edit',
      'category-history',
      'allocations',
      'assessments',
      'budget',
      'dues',
    ];
    if (!allowed.includes(view)) {
      this.go('list', '', true);
      return;
    }
    const key = `${this.context}|${view}|${record}|${panel}`;
    if (key === this.routeKey) return;
    const changed = this.view() !== view || this.record() !== record || this.routeKey === '';
    this.routeKey = key;
    this.busy.set(false);
    this.deleting.set(null);
    this.loading.set(false);
    this.lookupLoading.set(false);
    this.request++;
    this.lookupRequest++;
    this.view.set(view);
    if (view !== 'import-upload') this.clearWorkbook();
    this.record.set(record);
    this.panel.set(panel);
    this.message.set('');
    this.expense.set(null);
    this.batch.set(null);
    this.row.set(null);
    if (changed) {
      this.page.set(1);
      this.appliedSearch = '';
      this.search.reset();
      this.lookupPage.set(1);
      this.lookupSearch.reset();
      this.lookupRows.set([]);
      this.table.sortBy.set(view === 'accounts' ? 'name' : 'date');
      this.table.descending.set(view !== 'accounts');
    }
    if (view === 'expense-create') {
      this.expenseForm.reset({ date: '', description: '', amount: '', categoryId: '' });
      this.requestId = crypto.randomUUID();
      void this.lookup('categories');
    } else if (view === 'account-create') {
      this.accountForm.reset();
      this.requestId = crypto.randomUUID();
    } else if (view === 'import-upload') {
      void this.lookup('accounts');
    } else if (
      view !== 'receipts' &&
      view !== 'sepa-batches' &&
      view !== 'import-groups' &&
      view !== 'dashboard' &&
      view !== 'treasury' &&
      view !== 'outstanding' &&
      !this.categoriesView() &&
      view !== 'expense-report' &&
      view !== 'allocations' &&
      view !== 'budget' &&
      view !== 'dues' &&
      view !== 'assessments'
    )
      void this.reload();
  }
  protected async reload() {
    const request = ++this.request;
    const key = this.key();
    this.loading.set(true);
    this.message.set('');
    try {
      const page = this.page(),
        size = this.table.preferences.tablePageSize();
      const query = `?page=${page}&pageSize=${size}&search=${encodeURIComponent(this.appliedSearch)}&sortBy=${this.table.sortBy()}&descending=${this.table.descending()}`;
      const base = this.base();
      if (this.view() === 'list') {
        const data = await this.session.get<PageWindow<Expense>>(base + '/expenses' + query);
        if (request === this.request && key === this.key())
          this.expenses.set(this.table.read(data));
      } else if (this.view() === 'accounts') {
        const data = await this.session.get<PageWindow<Account>>(base + '/bank-accounts' + query);
        if (request === this.request && key === this.key())
          this.accounts.set(this.table.read(data));
      } else if (this.view() === 'imports') {
        const data = await this.session.get<PageWindow<Batch>>(
          base + `/statements?page=${page}&pageSize=${size}`,
        );
        if (request === this.request && key === this.key()) {
          this.batches.set(this.table.read(data));
          this.announceDeletion();
        }
      } else if (this.view() === 'expense-view') {
        const data = await this.session.get<Expense>(
          base + '/expenses/' + encodeURIComponent(this.record()),
        );
        if (request === this.request && key === this.key()) this.expense.set(data);
      } else if (this.view() === 'import-review') {
        const batchId = encodeURIComponent(this.record());
        const [batch, data] = await Promise.all([
          this.session.get<Batch>(base + '/statements/' + batchId),
          this.panel()
            ? this.session.get<Review>(
                base + '/statements/' + batchId + '/rows/' + encodeURIComponent(this.panel()),
              )
            : this.session.get<PageWindow<Review>>(
                base + `/statements/${batchId}/rows?page=${page}&pageSize=${size}`,
              ),
        ]);
        if (request !== this.request || key !== this.key()) return;
        this.batch.set(batch);
        if (this.resumedBatch === batch.id) {
          this.message.set($localize`Aquest extracte ja estava importat. Es reprèn la revisió.`);
          this.resumedBatch = '';
        }
        if (this.panel()) {
          this.row.set(data as Review);
          this.reviewForm.reset({
            action: '',
            categoryId: '',
            expenseId: '',
            acknowledge: false,
            rememberCategory: false,
            note: '',
          });
          this.lookupRows.set([]);
        } else this.rows.set(this.table.read(data as PageWindow<Review>));
      }
    } catch (e) {
      if (request === this.request && key === this.key())
        this.message.set(
          apiErrorMessage(e, $localize`No s'han pogut carregar les dades. Torna-ho a provar.`),
        );
    } finally {
      if (request === this.request && key === this.key()) this.loading.set(false);
    }
  }
  protected applySearch() {
    this.appliedSearch = this.search.value.trim();
    this.page.set(1);
    void this.reload();
  }
  protected sort(column: string, descending?: boolean) {
    if (descending === undefined) this.table.sort(column);
    else {
      this.table.sortBy.set(column);
      this.table.descending.set(descending);
    }
    this.page.set(1);
    void this.reload();
  }
  protected resize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.page.set(1);
    void this.reload();
  }
  protected pageTo(page: number) {
    this.page.set(page);
    void this.reload();
  }
  protected async lookup(
    kind: 'categories' | 'accounts' | 'expenses',
    page = 1,
    useSavedCategory = false,
  ) {
    if (kind === 'categories') {
      if (this.view() === 'expense-create') this.expenseForm.controls.categoryId.reset();
      else this.reviewForm.controls.categoryId.reset();
    } else if (kind === 'accounts') {
      this.mapping.controls.accountId.reset();
      this.accountChanged();
    } else this.reviewForm.controls.expenseId.reset();
    const request = ++this.lookupRequest;
    const key = this.key();
    this.lookupLoading.set(true);
    this.lookupPage.set(page);
    try {
      const endpoint =
        kind === 'categories'
          ? 'expense-categories'
          : kind === 'accounts'
            ? 'bank-accounts'
            : 'expenses';
      const data = await this.session.get<
        PageWindow<Choice & { description?: string; amount?: string; date?: string }>
      >(
        this.base() +
          `/${endpoint}?page=${page}&pageSize=10&search=${encodeURIComponent(this.lookupSearch.value.trim())}`,
      );
      if (request !== this.lookupRequest || key !== this.key()) return;
      this.lookupRows.set(
        data.items.map((r) => ({
          id: r.id,
          name: kind === 'expenses' ? `${r.date} · ${r.description} · ${r.amount} EUR` : r.name,
        })),
      );
      this.lookupNext.set(data.hasNext);
      if (useSavedCategory && this.row()?.categorySuggestion?.source === 'Rule')
        this.applyCategorySuggestion();
    } catch (e) {
      if (request === this.lookupRequest && key === this.key())
        this.message.set(apiErrorMessage(e, $localize`No s'han pogut carregar les opcions.`));
    } finally {
      if (request === this.lookupRequest && key === this.key()) this.lookupLoading.set(false);
    }
  }
  protected lookupKind() {
    return this.view() === 'import-upload'
      ? 'accounts'
      : this.view() === 'expense-create' || this.reviewForm.controls.action.value === 'Create'
        ? 'categories'
        : 'expenses';
  }
  protected actionChanged() {
    this.lookupSearch.reset();
    this.lookupRows.set([]);
    this.reviewForm.controls.categoryId.reset();
    this.reviewForm.controls.expenseId.reset();
    this.reviewForm.controls.acknowledge.setValue(false);
    this.reviewForm.controls.rememberCategory.reset();
    const action = this.reviewForm.controls.action.value;
    if (action === 'Create') void this.lookup('categories', 1, true);
    if (action === 'Link') void this.lookup('expenses');
  }
  protected reviewCategoryOptions() {
    const rows = this.lookupRows();
    const proposal = this.row()?.categorySuggestion;
    return proposal && !rows.some((row) => row.id === proposal.id) ? [proposal, ...rows] : rows;
  }

  protected applyCategorySuggestion() {
    const proposal = this.row()?.categorySuggestion;
    if (proposal) this.reviewForm.controls.categoryId.setValue(proposal.id);
  }

  protected async saveExpense() {
    if (this.busy() || this.expenseForm.invalid) return;
    const key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      const data = await this.session.post<Expense>(this.base() + '/expenses', {
        ...this.expenseForm.getRawValue(),
        amount: this.expenseForm.controls.amount.value.replace(',', '.'),
        currency: 'EUR',
        requestId: this.requestId,
      });
      if (key === this.key()) this.go('expense-view', data.id, true);
    } catch (e) {
      if (key === this.key())
        this.message.set(
          apiErrorMessage(e, $localize`No s'ha pogut registrar la despesa. Revisa les dades.`),
        );
    } finally {
      if (key === this.key()) this.busy.set(false);
    }
  }
  protected async saveAccount() {
    if (this.busy() || this.accountForm.invalid) return;
    const key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(this.base() + '/bank-accounts', {
        ...this.accountForm.getRawValue(),
        currency: 'EUR',
        requestId: this.requestId,
      });
      if (key === this.key()) this.go('accounts', '', true);
    } catch (e) {
      if (key === this.key())
        this.message.set(
          apiErrorMessage(e, $localize`No s'ha pogut crear el compte. El nom ha de ser únic.`),
        );
    } finally {
      if (key === this.key()) this.busy.set(false);
    }
  }
  protected async togglePreferred(account: Account) {
    if (this.busy()) return;
    const key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.base() + '/bank-accounts/' + encodeURIComponent(account.id) + '/preferred',
        { preferred: !account.isPreferred },
      );
      if (key === this.key()) await this.reload();
    } catch (e) {
      if (key === this.key())
        this.message.set(apiErrorMessage(e, $localize`No s'ha pogut canviar el compte preferit.`));
    } finally {
      if (key === this.key()) this.busy.set(false);
    }
  }
  protected fileChanged(event: Event) {
    this.selectedFile.set((event.target as HTMLInputElement).files?.[0] ?? null);
    this.mapping.controls.eur.setValue(false);
    this.clearWorkbook();
    this.clearSuggestion();
    if (this.isWorkbook() && this.mapping.controls.accountId.value) void this.inspectWorkbook();
    else this.autoSuggest();
  }
  protected accountChanged() {
    this.mapping.controls.eur.setValue(false);
    this.clearWorkbook();
    this.clearSuggestion();
    if (this.isWorkbook() && this.mapping.controls.accountId.value) void this.inspectWorkbook();
    else this.autoSuggest();
  }
  private clearWorkbook() {
    this.workbookRequest++;
    this.workbookSheets.set([]);
    this.worksheet.reset();
    this.workbookLoading.set(false);
    this.workbookMessage.set('');
  }
  protected sheetChanged() {
    this.mapping.controls.eur.setValue(false);
    this.clearSuggestion();
    this.autoSuggest();
  }
  private clearSuggestion() {
    this.layoutRequest++;
    this.layoutSuggestion.set(null);
    this.layoutBusy.set(false);
    this.layoutMessage.set('');
  }
  // A saved profile chosen by the operator wins over detection; detection can still be requested by hand.
  private autoSuggest() {
    if (!this.profileApplied) void this.suggestLayout();
  }
  protected async suggestLayout() {
    const file = this.selectedFile(),
      account = this.mapping.controls.accountId.value;
    if (!file || !account || this.view() !== 'import-upload') return;
    if (this.isWorkbook() && !this.worksheet.value) return;
    this.clearSuggestion();
    if (file.size > 2 * 1024 * 1024) {
      this.layoutMessage.set($localize`El fitxer supera el límit de 2 MiB.`);
      return;
    }
    const request = ++this.layoutRequest,
      key = this.key();
    const current = () =>
      request === this.layoutRequest &&
      key === this.key() &&
      file === this.selectedFile() &&
      account === this.mapping.controls.accountId.value;
    this.layoutBusy.set(true);
    try {
      const data = new FormData();
      data.append('file', file);
      if (this.isWorkbook()) data.append('sheetId', this.worksheet.value);
      const result = await this.session.post<StatementLayoutSuggestion>(
        this.base() + '/bank-accounts/' + account + '/statement-layout',
        data,
      );
      if (!current()) return;
      this.layoutSuggestion.set(result);
      if (result.mapping) this.applyMapping(result.mapping);
    } catch (error) {
      if (current())
        this.layoutMessage.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut detectar el format. Indica les columnes a mà o utilitza la plantilla.`,
          ),
        );
    } finally {
      if (current()) this.layoutBusy.set(false);
    }
  }
  protected confidenceLabel(confidence: StatementLayoutSuggestion['confidence']) {
    switch (confidence) {
      case 'high':
        return $localize`Detecció fiable`;
      case 'medium':
        return $localize`Detecció probable`;
      case 'low':
        return $localize`Detecció dubtosa`;
      default:
        return $localize`No s’ha reconegut el format`;
    }
  }
  protected layoutWarning(code: string) {
    switch (code) {
      case 'statement.suggest.tooFewRows':
        return $localize`El fitxer té massa poques files per detectar-ne el format.`;
      case 'statement.suggest.noData':
        return $localize`No s’han trobat files amb data i import.`;
      case 'statement.suggest.columnsNotFound':
        return $localize`No s’han pogut identificar les columnes de data, concepte i import.`;
      case 'statement.suggest.amountAssumed':
        return $localize`Hi ha diverses columnes numèriques: s’ha triat la primera com a import. Comprova que no sigui el saldo.`;
      case 'statement.suggest.dateFormatUnknown':
        return $localize`Les dates no segueixen cap format conegut. Comprova el format de data.`;
      case 'statement.suggest.amountFormatUnknown':
        return $localize`Alguns imports no tenen un format numèric reconegut.`;
      case 'statement.suggest.signUnknown':
        return $localize`Cap import és negatiu. Si el banc indica les sortides amb un altre signe, revisa l’opció de signe o les columnes de càrrec i abonament.`;
      default:
        return code;
    }
  }
  protected downloadTemplate() {
    downloadFile(
      new Blob([STATEMENT_TEMPLATE_CSV], { type: 'text/csv;charset=utf-8' }),
      STATEMENT_TEMPLATE_FILE,
    );
  }
  protected useTemplateLayout() {
    this.profileApplied = true;
    this.clearSuggestion();
    this.applyMapping(STATEMENT_TEMPLATE_MAPPING);
  }
  protected async inspectWorkbook() {
    const file = this.selectedFile(),
      account = this.mapping.controls.accountId.value;
    if (!file || !this.isWorkbook() || !account || this.view() !== 'import-upload') return;
    this.clearWorkbook();
    this.mapping.controls.eur.setValue(false);
    if (file.size > 2 * 1024 * 1024) {
      this.workbookMessage.set($localize`El fitxer supera el límit de 2 MiB.`);
      return;
    }
    const request = ++this.workbookRequest,
      key = this.key();
    this.workbookLoading.set(true);
    const current = () =>
      request === this.workbookRequest &&
      key === this.key() &&
      file === this.selectedFile() &&
      account === this.mapping.controls.accountId.value;
    try {
      const data = new FormData();
      data.append('file', file);
      const book = await this.session.post<{ sheets: { id: string; name: string }[] }>(
        this.base() + '/bank-accounts/' + account + '/statement-workbook',
        data,
      );
      if (current()) this.workbookSheets.set(book.sheets);
    } catch (error) {
      if (current())
        this.workbookMessage.set(
          apiErrorMessage(
            error,
            $localize`No s’han pogut llegir els fulls. Utilitza un fitxer .xlsx sense xifrat, macros ni enllaços externs, de fins a 2 MiB.`,
          ),
        );
    } finally {
      if (current()) this.workbookLoading.set(false);
    }
  }
  protected workbookReady() {
    return (
      !this.isWorkbook() ||
      (!this.workbookLoading() &&
        this.workbookSheets().some((sheet) => sheet.id === this.worksheet.value))
    );
  }
  protected statementMapping(): StatementMapping {
    const m = this.mapping.getRawValue();
    const column = (n: number | null) => (n === null ? null : n - 1);
    return {
      delimiter: m.delimiter,
      dateFormat: m.dateFormat,
      decimalSeparator: m.decimal,
      dateColumn: m.date - 1,
      descriptionColumn: m.description - 1,
      amountColumn: m.layout === 'signed' ? m.amount - 1 : null,
      debitColumn: m.layout === 'separate' ? m.debit - 1 : null,
      creditColumn: m.layout === 'separate' ? m.credit - 1 : null,
      referenceColumn: column(m.reference),
      valueDateColumn: column(m.valueDate),
      currencyColumn: column(m.currency),
      ...(m.emitter === null ? {} : { emitterColumn: m.emitter - 1 }),
      outflowsAreNegative: m.negative,
      hasHeader: m.header,
      ...(m.skip > 0 ? { skipRows: m.skip } : {}),
    };
  }
  protected applyProfile(m: StatementMapping) {
    this.profileApplied = true;
    this.clearSuggestion();
    this.applyMapping(m);
  }
  private applyMapping(m: StatementMapping) {
    const column = (n: number | null) => (n === null ? null : n + 1);
    this.mapping.patchValue({
      delimiter: m.delimiter,
      dateFormat: m.dateFormat,
      decimal: m.decimalSeparator,
      date: m.dateColumn + 1,
      description: m.descriptionColumn + 1,
      layout: m.amountColumn === null ? 'separate' : 'signed',
      amount: (m.amountColumn ?? 2) + 1,
      debit: (m.debitColumn ?? 2) + 1,
      credit: (m.creditColumn ?? 3) + 1,
      reference: column(m.referenceColumn),
      valueDate: column(m.valueDateColumn),
      currency: column(m.currencyColumn),
      emitter: column(m.emitterColumn ?? null),
      negative: m.outflowsAreNegative,
      header: m.hasHeader,
      skip: m.skipRows ?? 0,
      eur: false,
    });
  }
  protected async upload() {
    const file = this.selectedFile();
    if (!file || this.busy() || this.mapping.invalid || !this.workbookReady()) return;
    const key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      const m = this.mapping.getRawValue();
      const data = new FormData();
      data.append('file', file);
      data.append('currency', 'EUR');
      data.append('currencyConfirmed', 'true');
      data.append('mapping', JSON.stringify(this.statementMapping()));
      if (this.isWorkbook()) data.append('sheetId', this.worksheet.value);
      const result = await this.session.post<{ batchId: string; existing: boolean }>(
        this.base() + '/bank-accounts/' + m.accountId + '/statements',
        data,
      );
      if (key === this.key()) {
        this.resumedBatch = result.existing ? result.batchId : '';
        this.go('import-review', result.batchId);
      }
    } catch (e) {
      if (key === this.key())
        this.message.set(
          apiErrorMessage(
            e,
            $localize`No s'ha pogut llegir l’extracte. Revisa el format, les columnes, el full seleccionat i el límit de 2 MiB.`,
          ),
        );
    } finally {
      if (key === this.key()) this.busy.set(false);
    }
  }
  protected reviewInvalid() {
    const r = this.row(),
      f = this.reviewForm.getRawValue();
    return (
      !r ||
      r.status !== 'Pending' ||
      f.action === 'Pay' ||
      f.action === 'Return' ||
      this.reviewForm.invalid ||
      ((f.action === 'Create' || f.action === 'Link') && !this.canCreateRow()) ||
      (f.action === 'Create' && (!f.categoryId || (r.possibleMatch && !f.acknowledge))) ||
      (f.action === 'Link' && !f.expenseId)
    );
  }
  protected askDelete(target: Batch) {
    this.message.set('');
    this.deleting.set(target);
  }
  protected cancelDelete() {
    this.deleting.set(null);
  }
  private announceDeletion() {
    if (!this.deletedNotice) return;
    this.deletedNotice = false;
    this.message.set(
      $localize`Extracte eliminat. No s'ha incorporat cap moviment; pots tornar a importar el fitxer.`,
    );
  }
  protected async deleteBatch() {
    const target = this.deleting();
    if (!target || this.busy()) return;
    const key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.delete(this.base() + '/statements/' + encodeURIComponent(target.id));
      if (key !== this.key()) return;
      this.deleting.set(null);
      this.deletedNotice = true;
      if (this.view() === 'imports') await this.reload();
      else this.back('imports');
    } catch (e) {
      if (key === this.key()) {
        this.deleting.set(null);
        if (e instanceof HttpErrorResponse && e.status === 409) {
          await this.reload();
          this.message.set(
            $localize`L'extracte ja té moviments revisats o pagaments associats i no es pot eliminar.`,
          );
        } else this.message.set(apiErrorMessage(e, $localize`No s'ha pogut eliminar l'extracte.`));
      }
    } finally {
      if (key === this.key()) this.busy.set(false);
    }
  }
  protected async confirm() {
    const row = this.row();
    if (!row || this.busy() || this.reviewInvalid()) return;
    const key = this.key();
    this.busy.set(true);
    this.message.set('');
    try {
      const f = this.reviewForm.getRawValue();
      const result = await this.session.post<Review>(
        this.base() + '/statements/' + this.record() + '/rows/' + row.id + '/review',
        {
          version: row.version,
          action: f.action,
          categoryId: f.action === 'Create' ? f.categoryId : null,
          expenseId: f.action === 'Link' ? f.expenseId : null,
          acknowledgePossibleDuplicate: f.acknowledge,
          note: f.note || null,
          ...(f.action === 'Create' && f.rememberCategory ? { rememberCategory: true } : {}),
        },
      );
      if (key === this.key()) this.row.set(result);
    } catch (e) {
      if (key === this.key()) {
        if (e instanceof HttpErrorResponse && e.status === 409) {
          await this.reload();
          this.message.set(
            $localize`Hi ha canvis o noves coincidències. Revisa les dades abans de tornar a confirmar.`,
          );
        } else this.message.set(apiErrorMessage(e, $localize`No s'ha pogut confirmar l'acció.`));
      }
    } finally {
      if (key === this.key()) this.busy.set(false);
    }
  }
  protected amount(value: string) {
    const [whole, fraction = ''] = value.split('.');
    return whole + ',' + fraction.padEnd(2, '0');
  }
  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
  protected status(value: string) {
    return (
      {
        Pending: $localize`Pendent de revisar`,
        Paid: $localize`Pagament conciliat`,
        PartPaid: $localize`Càrrec parcialment assignat`,
        Returned: $localize`Devolució registrada`,
        Partial: $localize`Ingrés parcialment assignat`,
        Collected: $localize`Ingrés conciliat`,
        Created: $localize`Despesa creada`,
        Linked: $localize`Despesa vinculada`,
        Ignored: $localize`Ignorat`,
      }[value] ?? value
    );
  }
  protected error(code: string) {
    return statementRowError(code);
  }
}
