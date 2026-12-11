/// <reference types="@angular/localize" />
import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideReceipt } from '@ng-icons/lucide';
import { InstallmentReceipt, PropertyInstallment } from './installment-receipt';
import { SessionService } from './session.service';
import { PageWindow } from './shared/table-view';
import { UI_IMPORTS } from './shared/ui-imports';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { apiErrorMessage } from './api-error';

interface RuleOption {
  id: string;
  name: string;
}
interface Installment {
  dueDate: string;
  amount: string;
}
interface AgreementSummary {
  id: string;
  concept: string;
  reference: string;
  meetingDate: string;
  amount: string;
}
interface Agreement {
  installmentsGenerated: boolean;
  summary: AgreementSummary;
  snapshot: Preview;
}
interface Preview {
  fingerprint: string;
  allocation: {
    amount: string;
    ruleName: string;
    ruleVersion: number;
    shares: { propertyId: string; propertyName: string; amount: string }[];
    excluded: { propertyId: string; propertyName: string }[];
  };
  installments: Installment[];
}

function moneyControl() {
  return new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.pattern(/^\d{1,12}([.,]\d{1,2})?$/)],
  });
}
function installment() {
  return new FormGroup({
    dueDate: new FormControl('', { nonNullable: true, validators: Validators.required }),
    amount: moneyControl(),
  });
}

@Component({
  selector: 'app-assessment-preview',
  viewProviders: [provideIcons({ lucideReceipt })],
  imports: [NgIcon, InstallmentReceipt, ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './assessment-preview.html',
})
export class AssessmentPreviewComponent implements OnInit {
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly rules = signal<RuleOption[]>([]);
  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly result = signal<Preview | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly installments = new FormArray([installment()]);
  protected readonly form = new FormGroup({
    ruleId: new FormControl('', { nonNullable: true, validators: Validators.required }),
    amount: moneyControl(),
    installments: this.installments,
  });
  protected readonly mode = signal<'preview' | 'list' | 'detail'>('preview');
  protected readonly selected = signal<Agreement | null>(null);
  protected readonly agreements = signal<AgreementSummary[]>([]);
  protected readonly page = signal(1);
  protected readonly hasNext = signal(false);
  protected readonly agreementForm = new FormGroup({
    meetingDate: new FormControl('', { nonNullable: true, validators: Validators.required }),
    concept: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(200)],
    }),
    reference: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(200)],
    }),
  });
  private requestId = '';
  private revision = 0;
  private get agreementPath() {
    return `/api/communities/${this.communityId()}/assessments/agreements`;
  }
  private calculation() {
    const { ruleId, amount, installments } = this.form.getRawValue();
    return {
      ruleId,
      amount: amount.replace(',', '.'),
      installments: installments.map((row) => ({ ...row, amount: row.amount.replace(',', '.') })),
    };
  }
  protected async list(page = 1) {
    this.message.set('');
    this.busy.set(true);
    try {
      const data = await this.session.get<PageWindow<AgreementSummary>>(
        `${this.agreementPath}?page=${page}`,
      );
      if (this.destroy.destroyed) return;
      this.agreements.set(data.items);
      this.hasNext.set(data.hasNext);
      this.page.set(page);
      this.mode.set('list');
    } catch {
      this.message.set($localize`No s’han pogut carregar els acords.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected readonly reviewing = signal<PropertyInstallment | null>(null);
  protected readonly installmentNumber = signal(1);
  protected readonly propertyInstallments = signal<PropertyInstallment[]>([]);

  protected async showInstallment(number: number) {
    const agreement = this.selected();
    if (!agreement) return;
    this.busy.set(true);
    this.message.set('');
    this.reviewing.set(null);
    this.installmentNumber.set(number);
    this.propertyInstallments.set([]);
    try {
      const rows = await this.session.get<PropertyInstallment[]>(
        `${this.agreementPath}/${agreement.summary.id}/installments/${number}`,
      );
      if (!this.destroy.destroyed) this.propertyInstallments.set(rows);
    } catch {
      this.message.set($localize`No s’ha pogut consultar el venciment.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected async generateInstallments() {
    const agreement = this.selected();
    if (!agreement || this.busy()) return;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(`${this.agreementPath}/${agreement.summary.id}/installments`, {});
      if (this.destroy.destroyed) return;
      this.selected.set({ ...agreement, installmentsGenerated: true });
      await this.showInstallment(1);
    } catch {
      this.message.set($localize`No s’han pogut generar els venciments. Torna-ho a provar.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected async open(id: string) {
    this.message.set('');
    this.busy.set(true);
    try {
      const data = await this.session.get<Agreement>(this.agreementPath + '/' + id);
      if (this.destroy.destroyed) return;
      this.reviewing.set(null);
      this.selected.set(data);
      this.mode.set('detail');
      this.installmentNumber.set(1);
      this.propertyInstallments.set([]);
      if (data.installmentsGenerated) await this.showInstallment(1);
    } catch {
      this.message.set($localize`No s’ha pogut obrir l’acord.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected async confirm() {
    const result = this.result();
    if (!result || this.busy()) return;
    if (this.agreementForm.invalid) {
      this.message.set(
        $localize`Indica el concepte, la data de la reunió i la referència de l’acord.`,
      );
      return;
    }
    this.message.set('');
    this.busy.set(true);
    try {
      const id = await this.session.post<string>(this.agreementPath, {
        ...this.agreementForm.getRawValue(),
        requestId: this.requestId,
        calculation: this.calculation(),
        fingerprint: result.fingerprint,
      });
      if (this.destroy.destroyed) return;
      this.result.set(null);
      this.agreementForm.reset();
      await this.open(id);
    } catch (error) {
      if ((error as { status?: number }).status === 409) {
        this.result.set(null);
        this.message.set(
          $localize`Les dades han canviat. Torna a calcular la derrama i revisa els imports.`,
        );
      } else
        this.message.set(
          $localize`No s’ha pogut registrar l’acord. Consulta els acords registrats abans de tornar-ho a provar.`,
        );
    } finally {
      this.busy.set(false);
    }
  }

  constructor() {
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.revision++;
      this.result.set(null);
      this.message.set('');
    });
  }

  ngOnInit() {
    void this.loadRules();
  }
  protected async loadRules() {
    this.state.set('loading');
    const rules: RuleOption[] = [];
    try {
      for (let page = 1; ; page++) {
        const response = await this.session.get<PageWindow<RuleOption>>(
          `/api/communities/${this.communityId()}/allocation-rules?window=true&pageSize=100&page=${page}`,
        );
        if (this.destroy.destroyed) return;
        rules.push(...response.items);
        if (!response.hasNext) break;
      }
      this.rules.set(rules);
      if (rules.length === 1) this.form.controls.ruleId.setValue(rules[0].id);
      this.state.set('ready');
    } catch {
      if (!this.destroy.destroyed) this.state.set('error');
    }
  }

  protected addInstallment() {
    this.installments.push(installment());
  }
  protected async calculate() {
    if (this.busy()) return;
    if (this.form.invalid) {
      this.message.set(
        $localize`Tria una regla i completa els imports i les dates dels venciments.`,
      );
      return;
    }
    const version = this.revision;
    this.busy.set(true);
    this.message.set('');
    this.result.set(null);
    try {
      const result = await this.session.post<Preview>(
        `/api/communities/${this.communityId()}/assessments/preview`,
        this.calculation(),
      );
      if (!this.destroy.destroyed && version === this.revision) {
        this.requestId = crypto.randomUUID();
        this.result.set(result);
      }
    } catch (error) {
      if (!this.destroy.destroyed && version === this.revision)
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut calcular la derrama.`));
    } finally {
      if (!this.destroy.destroyed) this.busy.set(false);
    }
  }
}
