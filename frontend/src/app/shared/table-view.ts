/// <reference types="@angular/localize" />
import { inject, signal } from '@angular/core';
import { UiPreferencesStore } from '../ui-preferences.store';
export interface SortOption {
  value: string;
  label: string;
}
export interface PageWindow<T> {
  items: T[];
  page: number;
  pageSize: number;
  hasNext: boolean;
}
export class TableView {
  readonly preferences = inject(UiPreferencesStore);
  readonly sortBy;
  readonly descending;
  readonly hasNext = signal(false);
  constructor(sortBy = 'name', descending = false) {
    this.sortBy = signal(sortBy);
    this.descending = signal(descending);
  }
  query() {
    return `&window=true&sortBy=${this.sortBy()}&descending=${this.descending()}`;
  }
  sort(column: string) {
    this.descending.set(this.sortBy() === column ? !this.descending() : false);
    this.sortBy.set(column);
  }
  ariaSort(column: string): 'ascending' | 'descending' | 'none' {
    return this.sortBy() !== column ? 'none' : this.descending() ? 'descending' : 'ascending';
  }
  indicator(column: string) {
    return this.sortBy() !== column ? '↕' : this.descending() ? '↓' : '↑';
  }
  read<T>(response: PageWindow<T> | T[]): T[] {
    // Accept the existing array contract while older API instances drain during an update.
    this.hasNext.set(
      Array.isArray(response)
        ? response.length === this.preferences.tablePageSize()
        : response.hasNext,
    );
    return Array.isArray(response) ? response : response.items;
  }
}
