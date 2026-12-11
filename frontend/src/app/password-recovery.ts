/// <reference types="@angular/localize" />
import { Component, computed, DOCUMENT, inject, signal } from '@angular/core';
import { Location } from '@angular/common';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';

@Component({
  selector: 'app-password-recovery',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './password-recovery.html',
})
export class PasswordRecovery {
  private readonly session = inject(SessionService);
  private readonly location = inject(Location);
  private readonly query = new URLSearchParams(inject(DOCUMENT).location.search);
  private readonly token = this.query.get('password-reset') ?? '';
  protected readonly mode = signal<'request' | 'reset'>(this.token ? 'reset' : 'request');
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly failed = signal(false);
  protected readonly alertType = computed(() => (this.failed() ? 'destructive' : 'default'));
  protected readonly requestForm = new FormGroup({
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.email, Validators.maxLength(256)],
    }),
  });
  protected readonly resetForm = new FormGroup({
    email: new FormControl(this.query.get('email') ?? '', {
      nonNullable: true,
      validators: [Validators.required, Validators.email, Validators.maxLength(256)],
    }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  protected async request() {
    if (this.busy() || this.requestForm.invalid) return;
    await this.run(
      () => this.session.post('/api/session/password-reset/request', this.requestForm.getRawValue()),
      $localize`Si l’adreça correspon a un compte, rebràs un correu amb un enllaç vàlid durant una hora.`,
      $localize`No s’ha pogut enviar la sol·licitud. Torna-ho a provar d’aquí a uns minuts.`,
    );
  }

  protected async reset() {
    if (this.busy() || this.resetForm.invalid) return;
    const succeeded = await this.run(
      () =>
        this.session.post('/api/session/password-reset/confirm', {
          ...this.resetForm.getRawValue(),
          token: this.token,
        }),
      $localize`Contrasenya restablerta. Ja pots iniciar la sessió.`,
      $localize`No s’ha pogut restablir. L’enllaç pot haver caducat o ja s’ha utilitzat, o la contrasenya no compleix els requisits.`,
    );
    if (succeeded) {
      this.resetForm.reset();
      this.location.replaceState('/');
    }
  }

  protected requestAnother() {
    this.location.replaceState('/');
    this.message.set('');
    this.mode.set('request');
  }

  private async run(action: () => Promise<unknown>, success: string, failure: string) {
    this.busy.set(true);
    this.message.set('');
    try {
      await action();
      this.failed.set(false);
      this.message.set(success);
      return true;
    } catch {
      this.failed.set(true);
      this.message.set(failure);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
