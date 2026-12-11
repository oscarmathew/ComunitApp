/// <reference types="@angular/localize" />
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CommunitySummary, SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';

@Component({
  selector: 'app-community-form',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './community-form.html',
})
export class CommunityForm {
  readonly inModal = input(false);
  readonly community = input<CommunitySummary>();
  readonly saved = output<string>();
  readonly cancelled = output<void>();
  readonly refreshRequested = output<void>();
  private readonly session = inject(SessionService);
  private previousCommunityId: string | undefined;
  protected readonly createLabel = $localize`Crea una comunitat`;
  protected readonly editLabel = $localize`Edita la comunitat`;
  protected get fieldId(): string {
    return this.community() ? 'edit-community' : 'create-community';
  }
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly form = new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(200)],
    }),
    timeZoneId: new FormControl('Europe/Madrid', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
  });

  constructor() {
    effect(() => {
      const community = this.community();
      this.form.reset({
        name: community?.name ?? '',
        timeZoneId: community?.timeZoneId ?? 'Europe/Madrid',
      });
      if (community?.id !== this.previousCommunityId) this.message.set('');
      this.previousCommunityId = community?.id;
    });
  }

  protected reload(): void {
    this.message.set('');
    this.refreshRequested.emit();
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid) return;
    this.busy.set(true);
    this.message.set('');
    const community = this.community();
    try {
      const result = await this.session.post<{ id: string } | null>(
        community ? '/api/communities/' + community.id : '/api/communities',
        { ...this.form.getRawValue(), version: community?.version ?? 1 },
        community ? 'PUT' : 'POST',
      );
      this.message.set($localize`Comunitat desada.`);
      if (!community) this.form.reset({ name: '', timeZoneId: 'Europe/Madrid' });
      this.saved.emit(community?.id ?? result!.id);
    } catch (error) {
      this.message.set(
        apiErrorMessage(
          error,
          $localize`No s'ha pogut desar. Revisa les dades, la zona horària i els permisos.`,
        ),
      );
    } finally {
      this.busy.set(false);
    }
  }
}
