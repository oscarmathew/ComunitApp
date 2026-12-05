/// <reference types="@angular/localize" />
import { apiErrorMessage } from './api-error';
import { Component, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { ZardButtonComponent } from './shared/button/button.component';

interface PropertyDetails { id: string; name: string; kind: string; version: number; }

@Component({
  selector: 'app-properties',
  imports: [ReactiveFormsModule, ZardButtonComponent],
  template: `
    <section class="mt-8 max-w-lg">
      <h2 class="text-xl font-semibold" i18n>Finques</h2>
      @if (loading()) { <p role="status" i18n>Carregant…</p> }
      <ul class="mt-4 space-y-3">
        @for (property of properties(); track property.id) {
          <li class="rounded-lg border border-border bg-white p-3">
            <span>{{ property.name }}</span>
            <span class="ml-3 text-sm">{{ property.kind === 'Residential' ? residentialLabel : commercialLabel }}</span>
            @if (canEdit()) {
              <button z-button zType="outline" type="button" class="ml-3" (click)="edit(property)" i18n>Edita</button>
            }
          </li>
        } @empty {
          @if (!loading()) { <li i18n>Encara no hi ha finques.</li> }
        }
      </ul>
      <div class="mt-3 flex gap-3">
        <button z-button zType="outline" type="button" [disabled]="loading() || page() === 1"
          (click)="changePage(-1)" i18n>Anterior</button>
        <button z-button zType="outline" type="button" [disabled]="loading() || properties().length < 50"
          (click)="changePage(1)" i18n>Següent</button>
        <button z-button zType="outline" type="button" [disabled]="loading() || busy()"
          (click)="reload()" i18n>Recarrega</button>
      </div>
      @if (canEdit()) {
        <form [formGroup]="form" (ngSubmit)="save()" class="mt-6 space-y-3">
          <h3 class="font-semibold">{{ editingId() ? editLabel : createLabel }}</h3>
          <label for="property-name" class="block" i18n>Nom de la finca</label>
          <input id="property-name" formControlName="name" required maxlength="100"
            class="w-full rounded-lg border border-border bg-white p-3">
          <label for="property-kind" class="block" i18n>Tipus</label>
          <select id="property-kind" formControlName="kind" class="w-full rounded-lg border border-border bg-white p-3">
            <option value="Residential" i18n>Habitatge</option>
            <option value="Commercial" i18n>Local</option>
          </select>
          <button z-button type="submit" [disabled]="busy() || form.invalid" i18n>Desa la finca</button>
          @if (editingId()) {
            <button z-button zType="outline" type="button" (click)="reset()" i18n>Cancel·la</button>
          }
        </form>
      }
      @if (message()) { <p role="status" class="mt-3">{{ message() }}</p> }
    </section>
  `,
})
export class Properties {
  readonly communityId = input.required<string>();
  readonly canEdit = input(false);
  private readonly session = inject(SessionService);
  protected readonly properties = signal<PropertyDetails[]>([]);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly page = signal(1);
  private editingVersion = 1;
  protected readonly editingId = signal<string | null>(null);
  protected readonly residentialLabel = $localize`Habitatge`;
  protected readonly commercialLabel = $localize`Local`;
  protected readonly editLabel = $localize`Edita la finca`;
  protected readonly createLabel = $localize`Afegeix una finca`;
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    kind: new FormControl('Residential', { nonNullable: true }),
  });

  constructor() {
    effect(() => { const id = this.communityId(); this.page.set(1); this.reset(); void this.load(id); });
  }

  private async load(communityId: string, page = 1): Promise<void> {
    this.loading.set(true);
    this.properties.set([]);
    try {
      const rows = await this.session.get<PropertyDetails[]>('/api/communities/' + communityId + '/properties/?page=' + page + '&pageSize=50');
      if (communityId === this.communityId() && page === this.page()) this.properties.set(rows);
    } catch {
      if (communityId === this.communityId() && page === this.page()) this.message.set($localize`No s'han pogut carregar les finques.`);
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

  protected edit(property: PropertyDetails): void {
    this.editingId.set(property.id);
    this.editingVersion = property.version;
    this.form.setValue({ name: property.name, kind: property.kind });
    this.message.set('');
  }

  protected reset(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', kind: 'Residential' });
  }

  protected async save(): Promise<void> {
    if (this.busy() || this.form.invalid || !this.canEdit()) return;
    this.busy.set(true);
    this.message.set('');
    const communityId = this.communityId();
    const id = this.editingId();
    try {
      await this.session.post('/api/communities/' + communityId + '/properties/' + (id ?? ''),
        { ...this.form.getRawValue(), version: id ? this.editingVersion : 1 }, id ? 'PUT' : 'POST');
      this.reset();
      await this.load(communityId, this.page());
      this.message.set($localize`Finca desada.`);
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s'ha pogut desar la finca. Revisa les dades i els permisos.`));
    } finally {
      this.busy.set(false);
    }
  }
}
