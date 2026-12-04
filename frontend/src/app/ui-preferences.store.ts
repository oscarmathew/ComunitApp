import { DOCUMENT, inject, Injectable, signal } from '@angular/core';

const lastCommunityKey = 'comunitapp.ui.last-community';

@Injectable({ providedIn: 'root' })
export class UiPreferencesStore {
  private readonly document = inject(DOCUMENT);
  private readonly community = signal(this.readLastCommunity());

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
