/// <reference types="@angular/localize" />
import { Component, inject, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { ZardButtonComponent } from './shared/button/button.component';

@Component({
  selector: 'app-invitations',
  imports: [ReactiveFormsModule, ZardButtonComponent],
  template: `
    @if (communityId()) {
      <section class="mt-8 max-w-lg space-y-4">
        <h2 class="text-xl font-semibold" i18n>Convida una persona</h2>
        <form [formGroup]="issueForm" (ngSubmit)="issue()" class="space-y-3">
          <label for="invite-email" class="block" i18n>Correu de la persona convidada</label>
          <input id="invite-email" type="email" autocomplete="off" [formControl]="email"
            class="w-full rounded-lg border border-border bg-white p-3">
          <button z-button [disabled]="busy() || email.invalid" i18n>Crea la invitació</button>
        </form>
        @if (issuedToken()) {
          <p i18n>Comparteix aquest codi de manera privada amb el correu convidat. Caduca en 72 hores.</p>
          <textarea aria-label="Codi d’invitació" i18n-aria-label readonly
            class="w-full rounded-lg border border-border p-3" [value]="issuedToken()"></textarea>
        }
      </section>
    }
    <details class="mt-8 max-w-lg">
      <summary class="cursor-pointer font-semibold" i18n>Tens una invitació?</summary>
      <form [formGroup]="acceptForm" (ngSubmit)="accept()" class="mt-4 space-y-3">
        <label for="invitation-token" class="block" i18n>Codi d’invitació</label>
        <input id="invitation-token" formControlName="token" autocomplete="off"
          class="w-full rounded-lg border border-border bg-white p-3">
        @if (!signedIn()) {
          <p i18n>Si ja tens compte, inicia la sessió amb el correu convidat. Per crear un compte, tria una contrasenya.</p>
          <label for="new-password" class="block" i18n>Contrasenya nova</label>
          <input id="new-password" type="password" formControlName="password" autocomplete="new-password"
            class="w-full rounded-lg border border-border bg-white p-3">
        }
        <button z-button [disabled]="busy() || acceptForm.controls.token.invalid" i18n>Accepta la invitació</button>
      </form>
    </details>
    @if (message()) { <p role="status" class="mt-4">{{ message() }}</p> }
  `,
})
export class Invitations {
  readonly communityId = input<string>();
  readonly signedIn = input(false);
  readonly accepted = output<void>();
  private readonly session = inject(SessionService);
  protected readonly busy = signal(false);
  protected readonly issuedToken = signal('');
  protected readonly message = signal('');
  protected readonly email = new FormControl('', {
    nonNullable: true, validators: [Validators.required, Validators.email],
  });
  protected readonly issueForm = new FormGroup({ email: this.email });
  protected readonly acceptForm = new FormGroup({
    token: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/^[a-fA-F0-9]{64}$/)] }),
    password: new FormControl('', { nonNullable: true }),
  });

  protected async issue(): Promise<void> {
    if (this.busy() || this.email.invalid || !this.communityId()) return;
    this.busy.set(true);
    this.message.set('');
    this.issuedToken.set('');
    try {
      const result = await this.session.post<{ token: string }>(
        '/api/communities/' + this.communityId() + '/invitations', { email: this.email.value });
      this.issuedToken.set(result.token);
    } catch {
      this.message.set($localize`No s'ha pogut crear la invitació. Revisa el correu i els permisos.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected async accept(): Promise<void> {
    if (this.busy() || this.acceptForm.controls.token.invalid) return;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post('/api/invitations/accept', this.acceptForm.getRawValue());
      this.acceptForm.reset();
      this.message.set($localize`Invitació acceptada. Ja pots accedir amb el correu convidat.`);
      this.accepted.emit();
    } catch {
      this.message.set($localize`No s'ha pogut acceptar. Comprova el codi, el compte i la contrasenya. La contrasenya ha de tenir majúscules, minúscules, números i símbols.`);
    } finally {
      this.busy.set(false);
    }
  }
}
