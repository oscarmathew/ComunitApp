import { Component, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideDownload, lucideRefreshCw } from '@ng-icons/lucide';
import { SessionService } from './session.service';
import { PageWindow } from './shared/table-view';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';

import { downloadFile } from './shared/download-file';
import { money } from './finance-overview';
import { cents } from './budget-execution';

interface OutstandingReport extends PageWindow<Outstanding> {
  count: number;
  total: string;
  asOf: string;
}

interface Outstanding {
  id: string;
  property: string;
  propertyName: string;
  kind: string;
  payerName: string;
  dueDate: string;
  reference: string | null;
  amount: string;
  remaining: string;
  returned: boolean;
  overdue: boolean;
}

@Component({
  selector: 'app-outstanding-receipts',
  imports: [ReactiveFormsModule, CivilDatePipe, NgIcon, ...UI_IMPORTS],
  viewProviders: [provideIcons({ lucideDownload, lucideRefreshCw })],
  templateUrl: './outstanding-receipts.html',
})
export class OutstandingReceipts {
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly data = signal<OutstandingReport | null>(null);
  protected readonly failed = signal(false);
  protected readonly ordinary = $localize`Quota ordinària`;
  private readonly destroy = inject(DestroyRef);
  protected readonly downloading = signal(false);
  protected readonly exportFailed = signal(false);
  protected readonly maxRows = 5000;
  protected readonly formatAmount = (value: string) => money(cents(value));
  protected term = '';
  private request = 0;

  constructor() {
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        this.search.reset();
        this.term = '';
        void this.load(1, community);
      });
    });
  }

  protected filter() {
    this.term = this.search.value.trim();
    void this.load(1);
  }

  protected async download() {
    const data = this.data();
    if (
      !data?.count ||
      data.count > this.maxRows ||
      this.search.value.trim() !== this.term ||
      this.downloading()
    )
      return;
    const community = this.communityId();
    const request = this.request;
    this.downloading.set(true);
    this.exportFailed.set(false);
    try {
      const file = await this.session.download(
        `/api/communities/${community}/outstanding-receipts/export?search=${encodeURIComponent(this.term)}`,
      );
      if (!this.destroy.destroyed && request === this.request && community === this.communityId())
        downloadFile(file, 'comunitapp-impagats.csv');
    } catch {
      if (request === this.request) this.exportFailed.set(true);
    } finally {
      if (request === this.request) this.downloading.set(false);
    }
  }

  protected async load(page: number, community = this.communityId()) {
    const request = ++this.request;
    this.downloading.set(false);
    this.exportFailed.set(false);
    this.failed.set(false);
    this.data.set(null);
    try {
      const result = await this.session.get<OutstandingReport>(
        '/api/communities/' +
          community +
          '/outstanding-receipts?page=' +
          page +
          '&search=' +
          encodeURIComponent(this.term),
      );
      if (request === this.request && community === this.communityId()) this.data.set(result);
    } catch {
      if (request === this.request) this.failed.set(true);
    }
  }
}
