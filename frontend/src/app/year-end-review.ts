import { ZardCheckboxComponent } from './shared/checkbox';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Component, input, OnChanges, signal } from '@angular/core';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { downloadFile } from './shared/download-file';

interface Review {
  start: string;
  end: string;
  today: string;
  latestVersion: number;
  approvedVersion: number | null;
  totals: {
    expenses: string;
    payable: string;
    issued: string;
    receivable: string;
    priorAdjustments?: string | null;
    otherIncome?: string | null;
  };
  closure: { agreement: string; recordedAt: string } | null;
  fingerprint: string;
  canClose: boolean;
  accounts: {
    id: string;
    name: string;
    movements: number;
    pending: number;
    errors: number;
    undatedErrors: number;
    confirmedBalance: string | null;
  }[];
}

@Component({
  selector: 'app-year-end-review',
  imports: [ZardCheckboxComponent, ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './year-end-review.html',
})
export class YearEndReview implements OnChanges {
  readonly communityId = input.required<string>();
  readonly start = input.required<string>();
  protected readonly review = signal<Review | null>(null);
  protected readonly failed = signal(false);
  protected readonly loading = signal(false);
  private request = 0;
  protected readonly confirming = signal(false);
  protected readonly saving = signal(false);
  protected readonly saveError = signal(false);
  protected readonly downloading = signal(false);
  protected readonly downloadError = signal(false);
  protected readonly form = new FormGroup({
    agreement: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/), Validators.maxLength(500)],
    }),
    coverage: new FormControl(false, { nonNullable: true, validators: [Validators.requiredTrue] }),
  });
  private retry?: { agreement: string; requestId: string };

  protected money(value: string | null) {
    if (value === null) return $localize`No disponible`;
    return value.replace('.', ',') + ' €';
  }

  protected missingBalance(data: Review) {
    return !data.accounts.length || data.accounts.some((a) => a.confirmedBalance === null);
  }

  protected hasIssues(data: Review) {
    return data.accounts.some((a) => a.pending || a.errors || a.undatedErrors);
  }

  protected cancel() {
    this.confirming.set(false);
    this.saveError.set(false);
    this.form.reset();
    this.retry = undefined;
  }

  protected async close() {
    const data = this.review();
    if (!data?.canClose || data.closure || !this.confirming() || this.saving() || this.form.invalid)
      return;
    const agreement = this.form.controls.agreement.value.trim();
    if (this.retry?.agreement !== agreement)
      this.retry = { agreement, requestId: crypto.randomUUID() };
    const current = this.request;
    this.saving.set(true);
    this.saveError.set(false);
    try {
      const result = await this.session.post<Review>(
        `/api/communities/${this.communityId()}/financial-years/${data.start}/close`,
        { ...this.retry, coverageConfirmed: true, fingerprint: data.fingerprint },
      );
      if (current !== this.request) return;
      this.review.set(result);
      this.cancel();
    } catch {
      if (current === this.request) this.saveError.set(true);
    } finally {
      if (current === this.request) this.saving.set(false);
    }
  }

  constructor(private readonly session: SessionService) {}

  protected async download() {
    const data = this.review();
    if (!data || this.downloading()) return;
    const current = this.request;
    this.downloading.set(true);
    this.downloadError.set(false);
    try {
      const { file, name } = await this.session.downloadNamed(
        `/api/communities/${this.communityId()}/financial-years/${data.start}/export`,
      );
      // The server decides whether the year was closed when it built the file; another
      // administrator may have closed it after this screen loaded.
      if (current === this.request)
        downloadFile(
          file,
          name ?? `comunitapp-exercici-${data.start}${data.closure ? '' : '-provisional'}.zip`,
        );
    } catch {
      if (current === this.request) this.downloadError.set(true);
    } finally {
      if (current === this.request) this.downloading.set(false);
    }
  }

  ngOnChanges() {
    void this.load();
  }

  protected async load() {
    const current = ++this.request;
    this.saving.set(false);
    this.downloading.set(false);
    this.downloadError.set(false);
    this.cancel();
    this.review.set(null);
    this.failed.set(false);
    this.loading.set(true);
    try {
      const result = await this.session.get<Review>(
        `/api/communities/${this.communityId()}/financial-years/${this.start()}/review`,
      );
      if (current === this.request) this.review.set(result);
    } catch {
      if (current === this.request) this.failed.set(true);
    } finally {
      if (current === this.request) this.loading.set(false);
    }
  }
}
