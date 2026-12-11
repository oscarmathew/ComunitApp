/// <reference types="@angular/localize" />
import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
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
interface Preview {
  allocation: {
    amount: string;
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
  imports: [ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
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
  private revision = 0;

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
    const { ruleId, amount, installments } = this.form.getRawValue();
    this.busy.set(true);
    this.message.set('');
    this.result.set(null);
    try {
      const result = await this.session.post<Preview>(
        `/api/communities/${this.communityId()}/assessments/preview`,
        {
          ruleId,
          amount: amount.replace(',', '.'),
          installments: installments.map((row) => ({
            ...row,
            amount: row.amount.replace(',', '.'),
          })),
        },
      );
      if (!this.destroy.destroyed && version === this.revision) this.result.set(result);
    } catch (error) {
      if (!this.destroy.destroyed && version === this.revision)
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut calcular la derrama.`));
    } finally {
      if (!this.destroy.destroyed) this.busy.set(false);
    }
  }
}
