import { Component, input, OnChanges, signal } from '@angular/core';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { CivilDatePipe } from './shared/civil-date.pipe';

interface Review {
  start: string;
  end: string;
  today: string;
  latestVersion: number;
  approvedVersion: number | null;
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
  imports: [CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './year-end-review.html',
})
export class YearEndReview implements OnChanges {
  readonly communityId = input.required<string>();
  readonly start = input.required<string>();
  protected readonly review = signal<Review | null>(null);
  protected readonly failed = signal(false);
  protected readonly loading = signal(false);
  private request = 0;

  constructor(private readonly session: SessionService) {}

  ngOnChanges() {
    void this.load();
  }

  protected async load() {
    const current = ++this.request;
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
