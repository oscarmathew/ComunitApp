/// <reference types="@angular/localize" />
import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { A11yModule } from '@angular/cdk/a11y';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleQuestionMark } from '@ng-icons/lucide';
import { SessionService } from './session.service';
import {
  ZardPopoverComponent,
  ZardPopoverDirective,
  ZardPopoverTitleComponent,
} from './shared/popover';
import { UI_IMPORTS } from './shared/ui-imports';

export interface TwoFactorStatus {
  enabled: boolean;
  recoveryCodesLeft: number;
  required: boolean;
}

@Component({
  selector: 'app-account-security',
  imports: [
    ReactiveFormsModule,
    A11yModule,
    NgIcon,
    ZardPopoverDirective,
    ZardPopoverComponent,
    ZardPopoverTitleComponent,
    ...UI_IMPORTS,
  ],
  viewProviders: [provideIcons({ lucideCircleQuestionMark })],
  templateUrl: './account-security.html',
})
export class AccountSecurity {
  private readonly session = inject(SessionService);
  readonly setupRequired = input(false);
  readonly enabled = output<void>();
  protected readonly status = signal<TwoFactorStatus | undefined>(undefined);
  protected readonly setup = signal<{ sharedKey: string; authenticatorUri: string } | undefined>(
    undefined,
  );
  protected readonly recoveryCodes = signal<string[]>([]);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly failed = signal(false);
  protected readonly alertType = computed(() => (this.failed() ? 'destructive' : 'default'));
  protected readonly code = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.pattern(/^\s*\d{3}[\s-]?\d{3}\s*$/)],
  });
  protected readonly password = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required],
  });

  constructor() {
    void this.load();
  }

  protected async load() {
    try {
      this.status.set(await this.session.get<TwoFactorStatus>('/api/session/two-factor/status'));
    } catch {
      this.fail($localize`No s’ha pogut consultar la seguretat del compte.`);
    }
  }

  protected async begin() {
    await this.run(
      async () => {
        this.setup.set(await this.session.post('/api/session/two-factor/setup', {}));
        this.code.reset();
      },
      '',
      $localize`No s’ha pogut preparar l’aplicació d’autenticació.`,
    );
  }

  protected async enable() {
    if (this.code.invalid) return;
    const ok = await this.run(
      async () => {
        const result = await this.session.post<{ codes: string[] }>(
          '/api/session/two-factor/enable',
          { code: this.code.value },
        );
        this.recoveryCodes.set(result.codes);
        this.setup.set(undefined);
      },
      $localize`Verificació en dos passos activada. Desa els codis de recuperació en un lloc segur.`,
      $localize`El codi no és vàlid. Comprova l’hora del dispositiu i torna-ho a provar.`,
    );
    if (ok) {
      this.code.reset();
      await this.load();
      this.enabled.emit();
    }
  }

  protected async regenerate() {
    if (this.code.invalid) return;
    const ok = await this.run(
      async () => {
        const result = await this.session.post<{ codes: string[] }>(
          '/api/session/two-factor/recovery-codes',
          { code: this.code.value },
        );
        this.recoveryCodes.set(result.codes);
      },
      $localize`Codis nous generats. Els anteriors ja no són vàlids.`,
      $localize`El codi no és vàlid.`,
    );
    if (ok) {
      this.code.reset();
      await this.load();
    }
  }

  protected async disable() {
    if (this.password.invalid) return;
    const ok = await this.run(
      () => this.session.post('/api/session/two-factor/disable', { password: this.password.value }),
      $localize`Verificació en dos passos desactivada.`,
      $localize`No s’ha pogut desactivar. Revisa la contrasenya.`,
    );
    if (ok) {
      this.password.reset();
      this.recoveryCodes.set([]);
      await this.load();
    }
  }

  private fail(text: string) {
    this.failed.set(true);
    this.message.set(text);
  }

  private async run(action: () => Promise<unknown>, success: string, failure: string) {
    if (this.busy()) return false;
    this.busy.set(true);
    this.message.set('');
    try {
      await action();
      this.failed.set(false);
      this.message.set(success);
      return true;
    } catch {
      this.fail(failure);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
