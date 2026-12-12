import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';

interface Candidate {
  id: string;
  propertyId: string;
  version: number;
  kind: 'Ordinary' | 'Assessment';
  propertyName: string;
  payerName: string;
  dueDate: string;
  amount: string;
  reference: string | null;
}

@Component({
  selector: 'app-receipt-matches',
  imports: [ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './receipt-matches.html',
})
export class ReceiptMatches {
  readonly endpoint = input.required<string>();
  private readonly session = inject(SessionService);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly results = signal<PageWindow<Candidate> | null>(null);
  protected readonly failed = signal(false);
  private term = '';
  private request = 0;

  constructor() {
    effect(() => {
      const endpoint = this.endpoint();
      untracked(() => {
        this.search.reset();
        this.term = '';
        void this.load(1, endpoint);
      });
    });
  }

  protected filter() {
    this.term = this.search.value.trim();
    void this.load(1);
  }

  protected async load(page: number, endpoint = this.endpoint()) {
    const request = ++this.request;
    this.results.set(null);
    this.failed.set(false);
    try {
      const result = await this.session.get<PageWindow<Candidate>>(
        endpoint + '/candidates?page=' + page + '&search=' + encodeURIComponent(this.term),
      );
      if (request === this.request && endpoint === this.endpoint()) this.results.set(result);
    } catch {
      if (request === this.request && endpoint === this.endpoint()) this.failed.set(true);
    }
  }
}
