/// <reference types="@angular/localize" />
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { ZardButtonComponent } from './shared/button/button.component';

interface PersonDetails { id: string; name: string; email: string | null; version: number; }

@Component({
  selector: 'app-people',
  imports: [ReactiveFormsModule, ZardButtonComponent],
  template: `
    <section class="mt-8 max-w-lg">
      <h2 class="text-xl font-semibold" i18n>Persones</h2>
      @if (loading()) { <p role="status" i18n>Carregant…</p> }
      <ul class="mt-4 space-y-3">
        @for (person of people(); track person.id) {
          <li class="rounded-lg border border-border bg-white p-3">
            <span>{{ person.name }}</span>
            @if (person.email) { <span class="ml-3 text-sm">{{ person.email }}</span> }
            @if (canEdit()) {
              <button z-button zType="outline" type="button" class="ml-3" (click)="edit(person)" i18n>Edita</button>
            }
          </li>
        } @empty {
          @if (!loading()) { <li i18n>Encara no hi ha persones.</li> }
        }
      </ul>
      <div class="mt-3 flex gap-3">
        <button z-button zType="outline" type="button" [disabled]="loading() || page() === 1"
          (click)="changePage(-1)" i18n>Anterior</button>
        <button z-button zType="outline" type="button" [disabled]="loading() || people().length < 50"
          (click)="changePage(1)" i18n>Següent</button>
        <button z-button zType="outline" type="button" [disabled]="loading() || busy()"
          (click)="reload()" i18n>Recarrega</button>
      </div>
      @if (canEdit()) {
        <form [formGroup]="form" (ngSubmit)="save()" class="mt-6 space-y-3">
          <h3 class="font-semibold">{{ editingId() ? editLabel : createLabel }}</h3>
          <label for="person-name" class="block" i18n>Nom de la persona</label>
          <input id="person-name" formControlName="name" required maxlength="200"
            class="w-full rounded-lg border border-border bg-white p-3">
          <label for="person-email" class="block" i18n>Correu electrònic opcional</label>
          <input id="person-email" type="email" formControlName="email" maxlength="256"
            class="w-full rounded-lg border border-border bg-white p-3">
          <button z-button type="submit" [disabled]="busy() || form.invalid" i18n>Desa la persona</button>
          @if (editingId()) {
            <button z-button zType="outline" type="button" (click)="reset()" i18n>Cancel·la</button>
          }
        </form>
      }
      @if (message()) { <p role="status" class="mt-3">{{ message() }}</p> }
    </section>
  `,
})
export class People {
  readonly communityId = input.required<string>();
  readonly canEdit = input(false);
  private readonly session = inject(SessionService);
  protected readonly people = signal<PersonDetails[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly page = signal(1);
  private editingVersion = 1;
  protected readonly editingId = signal<string | null>(null);
  protected readonly editLabel = $localize`Edita la persona`;
  protected readonly createLabel = $localize`Afegeix una persona`;
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    email: new FormControl('', { nonNullable: true, validators: [Validators.email, Validators.maxLength(256)] }),
  });

  constructor() {
    effect(() => { const id = this.communityId(); this.page.set(1); this.reset(); void this.load(id); });
  }

  private async load(communityId: string, page = 1): Promise<void> {
    this.loading.set(true);
    this.people.set([]);
    try {
      const rows = await this.session.get<PersonDetails[]>('/api/communities/' + communityId + '/people/?page=' + page + '&pageSize=50');
      if (communityId === this.communityId() && page === this.page()) this.people.set(rows);
    } catch {
      if (communityId === this.communityId() && page === this.page()) this.message.set($localize`No s'han pogut carregar les persones.`);
    } finally {
      if (communityId === this.communityId() && page === this.page()) this.loading.set(false);
    }
  }

  protected changePage(delta: number): void {
    this.page.update(page => Math.max(1, page + delta));
    this.reset();
    void this.load(this.communityId(), this.page());
  }

  protected reload(): void {
    this.reset();
    this.message.set('');
    void this.load(this.communityId(), this.page());
  }

  protected edit(person: PersonDetails): void {
    this.editingId.set(person.id);
    this.editingVersion = person.version;
    this.form.setValue({ name: person.name, email: person.email ?? '' });
    this.message.set('');
  }

  protected reset(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', email: '' });
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid || !this.canEdit()) return;
    this.busy.set(true);
    this.message.set('');
    const communityId = this.communityId();
    const id = this.editingId();
    try {
      await this.session.post('/api/communities/' + communityId + '/people/' + (id ?? ''),
        { ...this.form.getRawValue(), version: id ? this.editingVersion : 1 }, id ? 'PUT' : 'POST');
      this.reset();
      await this.load(communityId, this.page());
      this.message.set($localize`Persona desada.`);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s'ha pogut desar la persona. Revisa les dades i els permisos.`));
    } finally {
      this.busy.set(false);
    }
  }
}
