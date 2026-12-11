/// <reference types="@angular/localize" />
import { Component, computed, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { ReactiveFormsModule, FormControl } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { UI_IMPORTS } from './shared/ui-imports';
import { ZardCheckboxComponent } from './shared/checkbox';
import { PageWindow } from './shared/table-view';
import { SessionService } from './session.service';
import { budgetComposition, BudgetPart } from './budget-composition';

@Component({
  selector: 'app-budget-preview',
  imports: [ReactiveFormsModule, ZardCheckboxComponent, ...UI_IMPORTS],
  templateUrl: './budget-preview.html',
})
export class BudgetPreview implements OnInit {
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly parts = signal<BudgetPart[]>([]);
  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly enabled = new FormControl(false, { nonNullable: true });
  protected readonly rate = new FormControl('', { nonNullable: true });
  private readonly includeReserve = toSignal(this.enabled.valueChanges, { initialValue: false });
  private readonly percent = toSignal(this.rate.valueChanges, { initialValue: '' });
  protected readonly result = computed(() =>
    budgetComposition(
      this.parts(),
      this.includeReserve() ? this.percent() : null,
      $localize`Fons de reserva`,
    ),
  );
  protected readonly colors = ['#2563eb', '#047857', '#be185d', '#7c3aed', '#0e7490', '#b45309'];
  protected readonly shareFormat = new Intl.NumberFormat('ca', { maximumFractionDigits: 2 });
  private readonly wholeFormat = new Intl.NumberFormat('ca');

  ngOnInit() {
    void this.load();
  }

  protected async load() {
    this.state.set('loading');
    const parts: BudgetPart[] = [];
    try {
      for (let page = 1; ; page++) {
        const response = await this.session.get<PageWindow<{ id: string; name: string }>>(
          `/api/communities/${this.communityId()}/expense-categories?page=${page}&pageSize=100&window=true&sortBy=name`,
        );
        if (this.destroy.destroyed) return;
        parts.push(...response.items.map((row) => ({ ...row, amount: '' })));
        if (!response.hasNext) break;
      }
      this.parts.set(parts);
      this.state.set('ready');
    } catch {
      if (!this.destroy.destroyed) this.state.set('error');
    }
  }

  protected change(id: string, amount: string) {
    this.parts.update((parts) => parts.map((p) => (p.id === id ? { ...p, amount } : p)));
  }

  protected euros(cents: bigint) {
    return (
      this.wholeFormat.format(cents / 100n) +
      ',' +
      (cents % 100n).toString().padStart(2, '0') +
      ' €'
    );
  }
}
