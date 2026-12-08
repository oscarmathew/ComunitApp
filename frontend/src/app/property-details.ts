/// <reference types="@angular/localize" />
import { DestroyRef } from '@angular/core';
import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';
interface Ownership {
  id: string;
  personName: string;
  validFrom: string;
  validTo: string | null;
  isSuperseded?: boolean;
}
interface Coefficient {
  value: string | null;
  model: string;
  policyVersion: number;
}
@Component({
  selector: 'app-property-details',
  imports: [CivilDatePipe, ...UI_IMPORTS],
  template: ` <div class="space-y-5">
    <header class="flex flex-wrap items-center justify-between gap-3">
      <div>
        <h2 class="break-words text-xl font-semibold">{{ propertyName() }}</h2>
        <p class="text-sm text-muted-foreground">
          @if (kind() === 'Commercial') {
            <span i18n>Local</span>
          } @else {
            <span i18n>Habitatge</span>
          }
        </p>
      </div>
      <button z-button zType="outline" type="button" (click)="back.emit()" i18n>
        Torna a finques
      </button>
    </header>
    @if (loading()) {
      <p role="status" i18n>Carregant detalls…</p>
    }
    @if (message()) {
      <z-alert [zDescription]="message()" />
    }
    @if (canEdit()) {
      <div class="flex flex-wrap gap-2">
        <button z-button zType="outline" type="button" (click)="edit.emit()" i18n>
          Edita les dades de la finca
        </button>
        <button z-button zType="outline" type="button" (click)="ownerships.emit()" i18n>
          Gestiona titularitats
        </button>
      </div>
      <div class="grid items-start gap-5 lg:grid-cols-2">
        <z-card class="min-w-0"
          ><z-card-header><h3 class="font-semibold" i18n>Coeficient</h3></z-card-header>
          <z-card-content>
            @if (coefficient(); as value) {
              @if (value.policyVersion) {
                <p class="mb-2 text-sm text-muted-foreground">
                  @if (value.model === 'Percentage') {
                    <span i18n>Percentatge</span>
                  } @else {
                    <span i18n>Pes relatiu</span>
                  }
                </p>
              }
              @if (value.policyVersion && value.value !== null) {
                <p class="break-all text-2xl font-semibold tabular-nums">
                  {{ display(value.value) }}
                  @if (value.model === 'Percentage') {
                    %
                  }
                </p>
              } @else {
                <p class="text-sm text-muted-foreground" i18n>Pendent d’informar</p>
              }
              <p class="mt-3 text-sm text-muted-foreground" i18n>
                Els coeficients es configuren a Configuració de la comunitat → Gestió de
                coeficients.
              </p>
            }
          </z-card-content>
        </z-card>
        <z-card class="min-w-0"
          ><z-card-header><h3 class="font-semibold" i18n>Titularitats</h3></z-card-header>
          <z-card-content
            ><ul class="divide-y">
              @for (owner of owners(); track owner.id) {
                <li class="py-3">
                  <p class="font-medium">{{ owner.personName }}</p>
                  <p class="text-sm text-muted-foreground">
                    <span i18n>Des de</span> {{ owner.validFrom | civilDate }}
                    @if (owner.validTo) {
                      · <span i18n>Fins a</span> {{ owner.validTo | civilDate }}
                    }
                  </p>
                </li>
              } @empty {
                @if (!loading()) {
                  <li class="text-sm text-muted-foreground" i18n>
                    No hi ha titularitats informades.
                  </li>
                }
              }
            </ul>
            @if (moreOwners()) {
              <p class="mt-3 text-sm text-muted-foreground" i18n>
                Hi ha més titularitats. Consulta-les a Gestiona titularitats.
              </p>
            }
          </z-card-content>
        </z-card>
      </div>
    }
  </div>`,
})
export class PropertyDetail {
  readonly communityId = input.required<string>();
  readonly propertyId = input.required<string>();
  readonly propertyName = input.required<string>();
  readonly kind = input.required<string>();
  readonly canEdit = input(false);
  readonly back = output<void>();
  readonly edit = output<void>();
  readonly ownerships = output<void>();
  private readonly session = inject(SessionService);
  protected readonly coefficient = signal<Coefficient | null>(null);
  protected readonly owners = signal<Ownership[]>([]);
  protected readonly moreOwners = signal(false);
  protected readonly loading = signal(false);
  protected readonly message = signal('');
  private request = 0;
  constructor() {
    inject(DestroyRef).onDestroy(() => {
      ++this.request;
    });
    effect(() => {
      const community = this.communityId(),
        property = this.propertyId(),
        canEdit = this.canEdit();
      untracked(() => {
        void this.load(community, property, canEdit);
      });
    });
  }
  protected display(value: string) {
    return value.replace('.', ',');
  }
  private async load(community: string, property: string, canEdit: boolean): Promise<void> {
    const request = ++this.request;
    this.coefficient.set(null);
    this.owners.set([]);
    this.moreOwners.set(false);
    this.message.set('');
    this.loading.set(false);
    if (!canEdit) return;
    this.loading.set(true);
    const path = `/api/communities/${community}/properties/${property}`;
    try {
      const [coefficient, owners] = await Promise.all([
        this.session.get<Coefficient>(path + '/coefficient'),
        this.session.get<PageWindow<Ownership>>(
          path + '/ownerships?window=true&page=1&pageSize=10',
        ),
      ]);
      if (request !== this.request) return;
      this.coefficient.set(coefficient);
      this.owners.set(owners.items.filter((owner) => !owner.isSuperseded));
      this.moreOwners.set(owners.hasNext);
    } catch {
      if (request === this.request)
        this.message.set($localize`No s'han pogut carregar els detalls de la finca.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
}
