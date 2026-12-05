/// <reference types="@angular/localize" />
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CommunitySummary, SessionService } from './session.service';
import { ZardButtonComponent } from './shared/button/button.component';

@Component({
  selector: 'app-community-form',
  imports: [ReactiveFormsModule, ZardButtonComponent],
  template: `
    <details class="mt-8 max-w-lg">
      <summary class="cursor-pointer font-semibold">{{ community() ? editLabel : createLabel }}</summary>
      <form [formGroup]="form" (ngSubmit)="save()" class="mt-4 space-y-3">
        <label [for]="fieldId + '-name'" class="block" i18n>Nom de la comunitat</label>
        <input [id]="fieldId + '-name'" formControlName="name" maxlength="200" required
          class="w-full rounded-lg border border-border bg-white p-3">
        <label [for]="fieldId + '-zone'" class="block" i18n>Zona horària</label>
        <input [id]="fieldId + '-zone'" formControlName="timeZoneId" maxlength="100" required
          placeholder="Europe/Madrid" class="w-full rounded-lg border border-border bg-white p-3">
        <button z-button type="submit" [disabled]="busy() || form.invalid" i18n>Desa</button>
      </form>
      @if (community()) {
        <button z-button zType="outline" type="button" class="mt-3" [disabled]="busy()"
          (click)="saved.emit(community()!.id)" i18n>Recarrega les dades</button>
      }
      @if (message()) { <p role="status" class="mt-3">{{ message() }}</p> }
    </details>
  `,
})
export class CommunityForm {
  readonly community = input<CommunitySummary>();
  readonly saved = output<string>();
  private readonly session = inject(SessionService);
  protected readonly createLabel = $localize`Crea una comunitat`;
  protected readonly editLabel = $localize`Edita la comunitat`;
  protected get fieldId(): string { return this.community() ? 'edit-community' : 'create-community'; }
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    timeZoneId: new FormControl('Europe/Madrid', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
  });

  constructor() {
    effect(() => {
      const community = this.community();
      this.form.reset({ name: community?.name ?? '', timeZoneId: community?.timeZoneId ?? 'Europe/Madrid' });
      this.message.set('');
    });
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid) return;
    this.busy.set(true);
    this.message.set('');
    const community = this.community();
    try {
      const result = await this.session.post<{ id: string } | null>(
        community ? '/api/communities/' + community.id : '/api/communities',
        { ...this.form.getRawValue(), version: community?.version ?? 1 }, community ? 'PUT' : 'POST');
      this.message.set($localize`Comunitat desada.`);
      if (!community) this.form.reset({ name: '', timeZoneId: 'Europe/Madrid' });
      this.saved.emit(community?.id ?? result!.id);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s'ha pogut desar. Revisa les dades, la zona horària i els permisos.`));
    } finally {
      this.busy.set(false);
    }
  }
}
