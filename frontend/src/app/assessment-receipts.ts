/// <reference types="@angular/localize" />
import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil } from '@ng-icons/lucide';
import { HttpErrorResponse } from '@angular/common/http';
import { UI_IMPORTS } from './shared/ui-imports';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { SessionService } from './session.service';

interface Payer {
  id: string;
  name: string;
  from: string;
  to: string | null;
}
interface Receipt {
  id: string;
  reference: string;
  dueDate: string;
  amount: string;
  ownershipId: string;
  payerName: string;
  version: number;
  reason: string | null;
  remaining?: string;
}
@Component({
  selector: 'app-assessment-receipts',
  viewProviders: [provideIcons({ lucidePencil })],
  imports: [NgIcon, ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './assessment-receipts.html',
})
export class AssessmentReceipts implements OnInit {
  readonly communityId = input.required<string>();
  readonly propertyId = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly correctionTitle = $localize`Rectifica el pagador`;
  protected readonly issueTitle = $localize`Emet un rebut de derrama`;
  protected readonly mode = signal<'list' | 'form' | 'review'>('list');
  protected readonly rows = signal<Receipt[]>([]);
  protected readonly current = signal<Receipt | null>(null);
  protected readonly options = signal<Payer[]>([]);
  protected readonly payer = signal<Payer | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly form = new FormGroup({
    reference: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(200)],
    }),
    dueDate: new FormControl('', { nonNullable: true, validators: Validators.required }),
    amount: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^\d{1,26}([.,]\d{1,2})?$/)],
    }),
    reason: new FormControl('', { nonNullable: true, validators: Validators.maxLength(1000) }),
  });
  private get path() {
    return `/api/communities/${this.communityId()}/properties/${this.propertyId()}/assessment-receipts`;
  }
  ngOnInit() {
    void this.list();
  }
  protected async list() {
    this.mode.set('list');
    this.message.set('');
    this.busy.set(true);
    try {
      const rows = await this.session.get<Receipt[]>(this.path);
      if (!this.destroy.destroyed) this.rows.set(rows);
    } catch {
      this.message.set($localize`No s’han pogut carregar els rebuts.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected edit(row: Receipt | null) {
    this.current.set(row);
    this.form.reset({
      reference: row?.reference ?? '',
      dueDate: row?.dueDate ?? '',
      amount: row?.amount ?? '',
      reason: '',
    });
    this.options.set([]);
    this.payer.set(null);
    this.message.set('');
    this.mode.set('form');
  }
  protected async review() {
    if (this.busy()) return;
    if (
      this.form.invalid ||
      !this.form.controls.reference.value.trim() ||
      (this.current() && !this.form.controls.reason.value.trim())
    ) {
      this.message.set(
        $localize`Revisa les dades del venciment i, si escau, el motiu de la rectificació.`,
      );
      return;
    }
    this.busy.set(true);
    this.message.set('');
    try {
      const options = await this.session.get<Payer[]>(
        this.path + '/payers?due=' + this.form.controls.dueDate.value,
      );
      if (this.destroy.destroyed) return;
      const candidates = options.filter((p) => p.id !== this.current()?.ownershipId);
      this.options.set(candidates);
      this.payer.set(candidates.length === 1 ? candidates[0] : null);
      if (!candidates.length) {
        this.message.set(
          $localize`Revisa les titularitats. Cal un titular únic o un relleu entre dos titulars amb dates consecutives.`,
        );
        return;
      }
      this.mode.set('review');
    } catch {
      this.message.set($localize`No s’han pogut consultar els titulars.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected selectPayer(id: string) {
    this.payer.set(this.options().find((p) => p.id === id) ?? null);
  }
  protected async confirm() {
    const payer = this.payer();
    if (this.busy() || !payer || this.mode() !== 'review') return;
    const row = this.current(),
      values = this.form.getRawValue();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(this.path + (row ? '/' + row.id + '/corrections' : ''), {
        ...values,
        amount: values.amount.replace(',', '.'),
        ownershipId: payer.id,
        expectedVersion: row?.version ?? 0,
        reason: row ? values.reason : null,
      });
      if (!this.destroy.destroyed) await this.list();
    } catch (error) {
      this.message.set(
        error instanceof HttpErrorResponse && error.status === 409
          ? $localize`El rebut ja existeix o les dades han canviat. Consulta l’historial abans de tornar-ho a provar.`
          : $localize`No s’ha pogut registrar el rebut. Revisa les dades.`,
      );
    } finally {
      this.busy.set(false);
    }
  }
}
