/// <reference types="@angular/localize" />
import {
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';
import { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';
import { StatementMapping, validStatementMapping } from './statement-mapping';
interface ProfileSummary {
  id: string;
  name: string;
}
interface ProfileDetails extends ProfileSummary {
  mapping: StatementMapping;
  currency: string;
  formatVersion: number;
}
@Component({
  selector: 'app-statement-import-profiles',
  host: { class: 'block' },
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './statement-import-profiles.html',
})
export class StatementImportProfiles {
  readonly communityId = input.required<string>();
  readonly accountId = input.required<string>();
  readonly mapping = input.required<StatementMapping>();
  readonly applied = output<StatementMapping>();
  private readonly session = inject(SessionService);
  protected readonly profiles = signal<ProfileSummary[]>([]);
  protected readonly page = signal(1);
  protected readonly hasNext = signal(false);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly selected = new FormControl('', { nonNullable: true });
  protected readonly name = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.maxLength(100)],
  });
  private request = 0;
  private operation = 0;
  private disposed = false;
  private signature = '';
  private requestId = '';
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.disposed = true;
      this.request++;
      this.operation++;
    });
    effect(() => {
      const community = this.communityId(),
        account = this.accountId();
      untracked(() => {
        this.request++;
        this.operation++;
        this.profiles.set([]);
        this.selected.reset();
        this.search.reset();
        this.name.reset();
        this.page.set(1);
        this.hasNext.set(false);
        this.message.set('');
        this.loading.set(false);
        this.busy.set(false);
        this.signature = '';
        this.requestId = '';
        if (community && account) void this.load();
      });
    });
  }
  private key() {
    return `${this.communityId()}|${this.accountId()}`;
  }
  private base() {
    return `/api/communities/${this.communityId()}/bank-accounts/${this.accountId()}/statement-profiles`;
  }
  protected async load(page = 1) {
    if (!this.accountId() || this.disposed) return;
    const request = ++this.request,
      key = this.key();
    this.loading.set(true);
    this.selected.reset();
    this.message.set('');
    this.page.set(page);
    try {
      const data = await this.session.get<PageWindow<ProfileSummary>>(
        this.base() +
          `?page=${page}&pageSize=10&sortBy=name&search=${encodeURIComponent(this.search.value.trim())}`,
      );
      if (request === this.request && key === this.key() && !this.disposed) {
        this.profiles.set(data.items);
        this.hasNext.set(data.hasNext);
      }
    } catch (error) {
      if (request === this.request && key === this.key() && !this.disposed) {
        this.profiles.set([]);
        this.hasNext.set(false);
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’han pogut carregar els perfils. Torna-ho a provar.`,
          ),
        );
      }
    } finally {
      if (request === this.request && key === this.key() && !this.disposed) this.loading.set(false);
    }
  }
  protected async apply() {
    if (!this.selected.value || this.busy() || this.loading()) return;
    const operation = ++this.operation,
      key = this.key(),
      layout = JSON.stringify(this.mapping()),
      selected = this.selected.value;
    this.busy.set(true);
    this.message.set('');
    try {
      const data = await this.session.get<ProfileDetails>(
        this.base() + '/' + encodeURIComponent(selected),
      );
      if (operation !== this.operation || key !== this.key() || this.disposed) return;
      if (selected !== this.selected.value || layout !== JSON.stringify(this.mapping())) {
        this.message.set(
          $localize`Has canviat les columnes mentre es carregava el perfil. Torna a aplicar-lo si vols substituir-les.`,
        );
      } else if (
        data.currency === 'EUR' &&
        ((data.formatVersion === 1 && !data.mapping.skipRows) ||
          (data.formatVersion === 2 && (data.mapping.skipRows ?? 0) > 0)) &&
        validStatementMapping(data.mapping)
      ) {
        this.applied.emit(data.mapping);
        this.message.set(
          $localize`Perfil aplicat. Revisa les columnes i confirma la moneda del fitxer.`,
        );
      } else this.message.set($localize`Aquest perfil no és compatible amb el format CSV actual.`);
    } catch (error) {
      if (operation === this.operation && key === this.key() && !this.disposed)
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut aplicar el perfil.`));
    } finally {
      if (operation === this.operation && key === this.key() && !this.disposed)
        this.busy.set(false);
    }
  }
  protected canSave() {
    return !!this.name.value.trim() && this.name.valid && validStatementMapping(this.mapping());
  }
  protected async save() {
    if (!this.accountId() || !this.canSave() || this.busy() || this.loading()) return;
    const operation = ++this.operation,
      key = this.key();
    const payload = { name: this.name.value.trim(), mapping: this.mapping() };
    const signature = JSON.stringify(payload);
    if (signature !== this.signature) {
      this.signature = signature;
      this.requestId = crypto.randomUUID();
    }
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post<ProfileDetails>(this.base(), {
        ...payload,
        requestId: this.requestId,
      });
      if (operation !== this.operation || key !== this.key() || this.disposed) return;
      this.search.setValue(payload.name);
      await this.load();
      if (operation === this.operation && key === this.key() && !this.disposed)
        this.message.set(
          $localize`Perfil desat per a aquest compte. El pots reutilitzar en altres extractes.`,
        );
    } catch (error) {
      if (operation === this.operation && key === this.key() && !this.disposed)
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar el perfil. Revisa les columnes i utilitza un nom únic per compte.`,
          ),
        );
    } finally {
      if (operation === this.operation && key === this.key() && !this.disposed)
        this.busy.set(false);
    }
  }
}
