/// <reference types="@angular/localize" />
import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideStar } from '@ng-icons/lucide';
import { apiErrorMessage } from './api-error';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';

export interface ContactDetails {
  id: string;
  name: string;
  trade: string;
  phone: string | null;
  email: string | null;
  notes: string | null;
  version: number;
  isArchived?: boolean;
  isPreferred?: boolean;
}

@Component({
  selector: 'app-contacts',
  imports: [ReactiveFormsModule, NgIcon, ...UI_IMPORTS],
  viewProviders: [provideIcons({ lucideStar })],
  templateUrl: './contacts.html',
})
export class Contacts {
  readonly communityId = input.required<string>();
  readonly canEdit = input(false);
  private readonly session = inject(SessionService);
  private request = 0;
  protected readonly markLabel = $localize`Marca preferit`;
  protected readonly unmarkLabel = $localize`Treu preferit`;
  protected readonly contacts = signal<ContactDetails[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly editorOpen = signal(false);
  protected readonly editing = signal<ContactDetails | null>(null);
  protected readonly includeArchived = new FormControl(false, { nonNullable: true });
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly archiveReason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.maxLength(1000)],
  });
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    trade: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    phone: new FormControl('', {
      nonNullable: true,
      validators: [Validators.maxLength(30), Validators.pattern(/^[0-9+\-(). ]*$/)],
    }),
    email: new FormControl('', { nonNullable: true, validators: [Validators.email, Validators.maxLength(256)] }),
    notes: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
  });

  constructor() {
    effect(() => {
      const id = this.communityId();
      untracked(() => {
        this.close();
        void this.load(id);
      });
    });
  }

  protected reload(): void {
    void this.load(this.communityId());
  }

  private async load(communityId: string): Promise<void> {
    const request = ++this.request;
    this.loading.set(true);
    try {
      const rows = await this.session.get<ContactDetails[]>(
        `/api/communities/${communityId}/contacts?pageSize=100&sortBy=trade&search=` +
          encodeURIComponent(this.search.value.trim()) +
          '&includeArchived=' +
          this.includeArchived.value,
      );
      if (request === this.request) this.contacts.set(rows);
    } catch {
      if (request === this.request) this.message.set($localize`No s'han pogut carregar els contactes.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  protected create(): void {
    this.editing.set(null);
    this.form.reset();
    this.message.set('');
    this.editorOpen.set(true);
  }

  protected edit(contact: ContactDetails): void {
    this.editing.set(contact);
    this.form.reset({
      name: contact.name,
      trade: contact.trade,
      phone: contact.phone ?? '',
      email: contact.email ?? '',
      notes: contact.notes ?? '',
    });
    this.archiveReason.reset();
    this.message.set('');
    this.editorOpen.set(true);
  }

  protected close(): void {
    this.editorOpen.set(false);
    this.editing.set(null);
  }

  protected async save(): Promise<void> {
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    const community = this.communityId();
    const current = this.editing();
    const body = { ...this.form.getRawValue(), version: current?.version ?? 1 };
    this.busy.set(true);
    try {
      if (current)
        await this.session.post(`/api/communities/${community}/contacts/${current.id}`, body, 'PUT');
      else await this.session.post(`/api/communities/${community}/contacts`, body);
      this.close();
      this.message.set($localize`Contacte desat.`);
      await this.load(community);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s'ha pogut desar el contacte.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected async togglePreferred(contact: ContactDetails): Promise<void> {
    if (this.busy()) return;
    const community = this.communityId();
    this.busy.set(true);
    try {
      await this.session.post(`/api/communities/${community}/contacts/${contact.id}/preferred`, {
        preferred: !contact.isPreferred,
        version: contact.version,
      });
      this.message.set($localize`Contacte preferit actualitzat.`);
      await this.load(community);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s'ha pogut actualitzar el contacte preferit.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected async setArchived(archived: boolean): Promise<void> {
    const current = this.editing();
    if (!current || this.archiveReason.invalid || this.busy()) {
      this.archiveReason.markAsTouched();
      return;
    }
    const community = this.communityId();
    this.busy.set(true);
    try {
      await this.session.post(
        `/api/communities/${community}/contacts/${current.id}/${archived ? 'archive' : 'restore'}`,
        { version: current.version, reason: this.archiveReason.value },
      );
      this.close();
      this.message.set(archived ? $localize`Contacte arxivat.` : $localize`Contacte restaurat.`);
      await this.load(community);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s'ha pogut canviar l'estat del contacte.`));
    } finally {
      this.busy.set(false);
    }
  }
}
