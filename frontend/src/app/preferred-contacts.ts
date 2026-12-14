/// <reference types="@angular/localize" />
import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { ContactDetails } from './contacts';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';

@Component({
  selector: 'app-preferred-contacts',
  imports: [...UI_IMPORTS],
  templateUrl: './preferred-contacts.html',
})
export class PreferredContacts {
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  private request = 0;
  protected readonly contacts = signal<ContactDetails[]>([]);
  protected readonly failed = signal(false);

  constructor() {
    effect(() => {
      const id = this.communityId();
      untracked(() => void this.load(id));
    });
  }

  private async load(communityId: string): Promise<void> {
    const request = ++this.request;
    this.failed.set(false);
    try {
      const rows = await this.session.get<ContactDetails[]>(
        `/api/communities/${communityId}/contacts?pageSize=100&sortBy=trade&preferredOnly=true`,
      );
      if (request === this.request) this.contacts.set(rows);
    } catch {
      if (request === this.request) {
        this.contacts.set([]);
        this.failed.set(true);
      }
    }
  }
}
