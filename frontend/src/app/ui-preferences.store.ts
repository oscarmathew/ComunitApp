import { DOCUMENT, inject, Injectable, signal } from '@angular/core';

const lastCommunityKey = 'comunitapp.ui.last-community';

@Injectable({ providedIn: 'root' })
export class UiPreferencesStore {
  private readonly document = inject(DOCUMENT);
  private readonly community = signal(this.readLastCommunity());

  private readonly density = signal<'default' | 'compact' | 'comfortable'>(this.readDensity());
  private readonly pageSize = signal(this.readPageSize());
  readonly tableDensity = this.density.asReadonly();
  readonly tablePageSize = this.pageSize.asReadonly();

  setTableDensity(value: string): void {
    if (value !== 'default' && value !== 'compact' && value !== 'comfortable') return;
    this.density.set(value);
    this.persist('comunitapp.ui.table-density', value);
  }
  setTablePageSize(value: number): void {
    if (![10, 25, 50, 100].includes(value)) return;
    this.pageSize.set(value);
    this.persist('comunitapp.ui.table-page-size', String(value));
  }
  private persist(key: string, value: string) {
    try {
      this.document.defaultView?.localStorage.setItem(key, value);
    } catch {
      /* Session preference remains available. */
    }
  }
  private readDensity(): 'default' | 'compact' | 'comfortable' {
    try {
      const value = this.document.defaultView?.localStorage.getItem('comunitapp.ui.table-density');
      return value === 'compact' || value === 'comfortable' ? value : 'default';
    } catch {
      return 'default';
    }
  }
  private readPageSize(): number {
    try {
      const value = Number(
        this.document.defaultView?.localStorage.getItem('comunitapp.ui.table-page-size'),
      );
      return [10, 25, 50, 100].includes(value) ? value : 50;
    } catch {
      return 50;
    }
  }

  readonly lastCommunityId = this.community.asReadonly();

  setLastCommunity(communityId: string): void {
    this.community.set(communityId);

    try {
      this.document.defaultView?.localStorage.setItem(lastCommunityKey, communityId);
    } catch {
      // The preference remains available for the current session when storage is blocked.
    }
  }

  private readLastCommunity(): string | null {
    try {
      return this.document.defaultView?.localStorage.getItem(lastCommunityKey) ?? null;
    } catch {
      return null;
    }
  }
}
