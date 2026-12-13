import { CdkDrag, CdkDropList } from '@angular/cdk/drag-drop';
import { Component, computed, input, output } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideX } from '@ng-icons/lucide';
import { BudgetPart } from './budget-composition';
import { UI_IMPORTS } from './shared/ui-imports';

@Component({
  selector: 'app-budget-part-picker',
  imports: [CdkDrag, CdkDropList, NgIcon, ReactiveFormsModule, ...UI_IMPORTS],
  providers: [provideIcons({ lucidePlus, lucideX })],
  templateUrl: './budget-part-picker.html',
})
export class BudgetPartPicker {
  readonly categories = input.required<BudgetPart[]>();
  readonly selected = input.required<BudgetPart[]>();
  readonly added = output<BudgetPart[]>();
  readonly removed = output<string>();
  protected removeLabel(name: string) {
    return $localize`Treu ${name} del pressupost`;
  }

  protected readonly search = new FormControl('', { nonNullable: true });
  private readonly term = toSignal(this.search.valueChanges, { initialValue: '' });
  protected readonly available = computed(() => {
    const ids = new Set(this.selected().map((part) => part.id));
    return this.categories().filter((part) => !ids.has(part.id));
  });
  protected readonly matches = computed(() => {
    const term = this.term().trim().toLocaleLowerCase();
    return this.available().filter((part) => part.name.toLocaleLowerCase().includes(term));
  });
}
