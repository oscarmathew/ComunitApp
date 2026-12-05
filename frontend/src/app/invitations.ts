/// <reference types="@angular/localize" />
import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';

@Component({
  selector: 'app-invitations',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './invitations.html',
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
    nonNullable: true,
    validators: [Validators.required, Validators.email],
  });
  protected readonly issueForm = new FormGroup({ email: this.email });
  protected readonly acceptForm = new FormGroup({
    token: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^[a-fA-F0-9]{64}$/)],
    }),
    password: new FormControl('', { nonNullable: true }),
  });

  constructor() {
    effect(() => {
      this.communityId();
      this.issuedToken.set('');
      this.email.reset();
      this.message.set('');
    });
  }

  protected async issue(): Promise<void> {
    if (this.busy() || this.email.invalid || !this.communityId()) return;
    const communityId = this.communityId()!;
    this.busy.set(true);
    this.message.set('');
    this.issuedToken.set('');
    try {
      const result = await this.session.post<{ token: string }>(
        '/api/communities/' + communityId + '/invitations',
        { email: this.email.value },
      );
      if (communityId === this.communityId()) this.issuedToken.set(result.token);
    } catch {
      if (communityId === this.communityId())
        this.message.set(
          $localize`No s'ha pogut crear la invitació. Revisa el correu i els permisos.`,
        );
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
      this.message.set(
        $localize`No s'ha pogut acceptar. Comprova el codi, el compte i la contrasenya. La contrasenya ha de tenir majúscules, minúscules, números i símbols.`,
      );
    } finally {
      this.busy.set(false);
    }
  }
}
