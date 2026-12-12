/// <reference types="@angular/localize" />
import { Component, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { CivilDatePipe } from './shared/civil-date.pipe';

interface Payer {
  id: string;
  name: string;
}
export interface PropertyInstallment {
  propertyId: string;
  propertyName: string;
  amount: string;
  dueDate: string;
  receiptId: string | null;
  remaining?: string;
  payerName: string | null;
}
@Component({
  selector: 'app-installment-receipt',
  imports: [CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './installment-receipt.html',
})
export class InstallmentReceipt implements OnInit {
  readonly communityId = input.required<string>();
  readonly agreementId = input.required<string>();
  readonly number = input.required<number>();
  readonly installment = input.required<PropertyInstallment>();
  readonly back = output<void>();
  readonly issued = output<void>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly payers = signal<Payer[]>([]);
  protected readonly selected = signal<Payer | null>(null);
  protected readonly state = signal<'loading' | 'ready' | 'loadError' | 'issuing' | 'conflict'>(
    'loading',
  );
  protected readonly message = signal('');
  private get base() {
    return `/api/communities/${this.communityId()}/properties/${this.installment().propertyId}/assessment-receipts`;
  }
  ngOnInit() {
    void this.load();
  }
  protected async load() {
    this.state.set('loading');
    this.message.set('');
    this.selected.set(null);
    try {
      const payers = await this.session.get<Payer[]>(
        this.base + '/payers?due=' + this.installment().dueDate,
      );
      if (this.destroy.destroyed) return;
      this.payers.set(payers);
      this.selected.set(payers.length === 1 ? payers[0] : null);
      this.state.set('ready');
    } catch {
      this.state.set('loadError');
      this.message.set($localize`No s’han pogut consultar els titulars.`);
    }
  }
  protected select(id: string) {
    this.selected.set(this.payers().find((p) => p.id === id) ?? null);
  }
  protected async confirm() {
    const payer = this.selected();
    if (!payer || this.state() !== 'ready') return;
    this.state.set('issuing');
    this.message.set('');
    try {
      await this.session.post(
        this.base + `/agreements/${this.agreementId()}/installments/${this.number()}`,
        { ownershipId: payer.id },
      );
      if (!this.destroy.destroyed) this.issued.emit();
    } catch (error) {
      this.state.set('conflict');
      this.message.set(
        error instanceof HttpErrorResponse && error.status === 409
          ? $localize`Ja hi ha un rebut coincident o la titularitat ha canviat. Torna al venciment i revisa els rebuts de la finca.`
          : $localize`No s’ha pogut confirmar l’emissió. Torna al venciment per consultar-ne l’estat.`,
      );
    }
  }
}
