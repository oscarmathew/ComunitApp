/// <reference types="@angular/localize" />
import { Component, computed, input, output, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';

export interface Amounts {
  ordinary: string;
  reserve: string;
  total: string;
  reservePercent: string;
}

export interface PropertyDue {
  propertyId: string;
  propertyName: string;
  amounts: Amounts;
}

export interface DueMonthReview {
  preview: {
    dueDate: string;
    collectionAccount: { name: string };
    reserveAccount: { name: string } | null;
    totals: Amounts;
  };
  reviewToken: string;
  properties: {
    due: PropertyDue;
    payers: { id: string; name: string; from: string; to: string | null }[];
  }[];
}

export interface DueMonthEntry {
  id: string;
  dueDate: string;
  budgetStart: string;
  budgetVersion: number;
  collectionName: string;
  reserveName: string | null;
}

export interface DueMonthDetails {
  entry: DueMonthEntry;
  properties: {
    due: PropertyDue;
    payerName: string | null;
    receipt: { id: string; issuedAt: string; remaining?: string | null; cancelled?: boolean } | null;
  }[];
}

export interface DuePayerChoice {
  propertyId: string;
  ownershipId: string;
}

@Component({
  selector: 'app-due-month',
  host: { class: 'block min-w-0 max-w-full' },
  imports: [CivilDatePipe, NgTemplateOutlet, ...UI_IMPORTS],
  templateUrl: './due-month.html',
})
export class DueMonth {
  readonly review = input<DueMonthReview | null>(null);
  readonly detail = input<DueMonthDetails | null>(null);
  readonly busy = input(false);
  readonly confirm = output<DuePayerChoice[]>();
  readonly close = output<void>();
  readonly manage = output<string>();
  readonly issue = output<string>();
  protected readonly confirmingIssue = signal<string | null>(null);
  protected readonly pendingReceipts = computed(
    () =>
      this.detail()?.properties.filter((row) => row.due.amounts.total !== '0.00' && !row.receipt)
        .length ?? 0,
  );
  protected readonly issuedReceipts = computed(
    () => this.detail()?.properties.filter((row) => row.receipt && !row.receipt.cancelled).length ?? 0,
  );
  protected readonly selections = signal<Record<string, string | undefined>>({});
  protected readonly incomplete = computed(() =>
    this.review()?.properties.some(
      ({ due, payers }) =>
        due.amounts.total !== '0.00' &&
        (payers.length === 0 || (payers.length > 1 && !this.selections()[due.propertyId])),
    ),
  );

  protected selectPayer(propertyId: string, ownershipId: string) {
    this.selections.update((selected) => ({ ...selected, [propertyId]: ownershipId }));
  }

  protected confirmMonth() {
    const review = this.review();
    if (this.busy() || !review || this.incomplete()) return;
    const payers: DuePayerChoice[] = [];
    for (const row of review.properties) {
      const ownershipId = this.selections()[row.due.propertyId];
      if (row.payers.length > 1 && ownershipId)
        payers.push({ propertyId: row.due.propertyId, ownershipId });
    }
    this.confirm.emit(payers);
  }

  protected confirmIssue(id: string) {
    if (this.busy() || this.confirmingIssue() !== id || !this.pendingReceipts()) return;
    this.issue.emit(id);
  }

  protected euros(amount: string) {
    return amount.replace('.', ',') + ' €';
  }
}
