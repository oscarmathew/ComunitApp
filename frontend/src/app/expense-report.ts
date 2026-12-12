/// <reference types="@angular/localize" />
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
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideDownload, lucideEye, lucidePrinter } from '@ng-icons/lucide';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { UI_IMPORTS } from './shared/ui-imports';
import { LIST_IMPORTS } from './shared/list-controls';
import { TableView, PageWindow } from './shared/table-view';
import { CivilDatePipe } from './shared/civil-date.pipe';
interface ReportRow {
  id: string;
  date: string;
  description: string;
  categoryName: string;
  amount: string;
}
interface Report {
  count: number;
  total: string;
  currency: string;
  rows: PageWindow<ReportRow>;
  communityName: string;
  categories: { id: string; name: string; count: number; total: string }[];
}
@Component({
  selector: 'app-expense-report',
  imports: [ReactiveFormsModule, NgIcon, CivilDatePipe, ...UI_IMPORTS, ...LIST_IMPORTS],
  viewProviders: [provideIcons({ lucideDownload, lucideEye, lucidePrinter })],
  templateUrl: './expense-report.html',
})
export class ExpenseReport {
  readonly communityId = input.required<string>();
  readonly active = input(true);
  readonly viewExpense = output<string>();
  protected readonly report = signal<Report | null>(null);
  protected readonly loading = signal(false);
  protected readonly downloading = signal(false);
  protected readonly message = signal('');
  protected readonly table = new TableView('date', true);
  protected readonly page = signal(1);
  protected readonly sortOptions = [
    { value: 'date', label: $localize`Data` },
    { value: 'description', label: $localize`Concepte` },
    { value: 'amount', label: $localize`Import` },
  ];
  protected readonly filters = new FormGroup(
    {
      from: new FormControl('', { nonNullable: true }),
      to: new FormControl('', { nonNullable: true }),
      search: new FormControl('', { nonNullable: true, validators: Validators.maxLength(100) }),
    },
    {
      validators: (group) => {
        const { from, to } = group.value;
        return from && to && from > to ? { period: true } : null;
      },
    },
  );
  private readonly session = inject(SessionService);
  protected applied = { from: '', to: '', search: '' };
  private context = '';
  private request = 0;
  private downloadRequest = 0;
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.request++;
      this.downloadRequest++;
    });
    effect(() => {
      const community = this.communityId(),
        active = this.active();
      untracked(() => {
        this.request++;
        this.downloadRequest++;
        this.loading.set(false);
        this.downloading.set(false);
        if (community !== this.context) {
          this.context = community;
          this.applied = { from: '', to: '', search: '' };
          this.filters.reset(this.applied);
          this.page.set(1);
          this.report.set(null);
          this.table.sortBy.set('date');
          this.table.descending.set(true);
          this.message.set('');
        }
        if (community && active) void this.reload();
      });
    });
  }
  private query(paging: boolean) {
    const params = new URLSearchParams({
      sortBy: this.table.sortBy(),
      descending: String(this.table.descending()),
    });
    if (this.applied.from) params.set('from', this.applied.from);
    if (this.applied.to) params.set('to', this.applied.to);
    if (this.applied.search) params.set('search', this.applied.search);
    if (paging) {
      params.set('page', String(this.page()));
      params.set('pageSize', String(this.table.preferences.tablePageSize()));
    }
    return '?' + params.toString();
  }
  protected async reload() {
    const request = ++this.request,
      community = this.communityId();
    this.loading.set(true);
    this.message.set('');
    this.report.set(null);
    this.table.hasNext.set(false);
    try {
      const data = await this.session.get<Report>(
        `/api/communities/${community}/expense-report` + this.query(true),
      );
      if (request === this.request && community === this.communityId() && this.active()) {
        this.report.set(data);
        this.table.read(data.rows);
      }
    } catch (error) {
      if (request === this.request && community === this.communityId() && this.active())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut carregar el resum. Revisa les dates i torna-ho a provar.`,
          ),
        );
    } finally {
      if (request === this.request && community === this.communityId()) this.loading.set(false);
    }
  }
  protected apply() {
    if (this.filters.invalid || this.loading()) return;
    this.applied = {
      ...this.filters.getRawValue(),
      search: this.filters.controls.search.value.trim(),
    };
    this.filters.markAsPristine();
    this.page.set(1);
    void this.reload();
  }
  protected clear() {
    this.filters.reset({ from: '', to: '', search: '' });
    this.apply();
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
  protected pageTo(page: number) {
    this.page.set(page);
    void this.reload();
  }
  protected resize(size: number) {
    this.table.preferences.setTablePageSize(size);
    this.page.set(1);
    void this.reload();
  }
  protected async download() {
    if (!this.report() || this.loading() || this.downloading() || this.filters.dirty) return;
    const request = ++this.downloadRequest,
      community = this.communityId();
    this.downloading.set(true);
    this.message.set('');
    try {
      const file = await this.session.download(
        `/api/communities/${community}/expense-report/export` + this.query(false),
      );
      if (request !== this.downloadRequest || community !== this.communityId() || !this.active())
        return;
      const url = URL.createObjectURL(file);
      const link = document.createElement('a');
      link.href = url;
      link.download = 'comunitapp-despeses.csv';
      document.body.appendChild(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) {
      if (request === this.downloadRequest && community === this.communityId() && this.active())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut exportar. Limita el període o la cerca a un màxim de 5.000 despeses i torna-ho a provar.`,
          ),
        );
    } finally {
      if (request === this.downloadRequest && community === this.communityId())
        this.downloading.set(false);
    }
  }
  protected print() {
    if (this.active() && this.report() && !this.filters.dirty) window.print();
  }

  protected amount(value: string) {
    const [whole, cents = ''] = value.split('.');
    return whole + ',' + cents.padEnd(2, '0');
  }
}
