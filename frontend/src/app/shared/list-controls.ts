/// <reference types="@angular/localize" />
import { Component, input, output, TemplateRef } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { A11yModule } from '@angular/cdk/a11y';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEllipsisVertical, lucideRefreshCw } from '@ng-icons/lucide';
import { ZardPopoverDirective, ZardPopoverComponent, ZardPopoverTitleComponent } from './popover';
import { ZardNativeSelectDirective } from './native-select';
import { ZardButtonComponent } from './button';
import {
  ZardPaginationComponent,
  ZardPaginationContentComponent,
  ZardPaginationItemComponent,
} from './pagination';
import { SortOption } from './table-view';
@Component({
  selector: 'app-list-controls',
  imports: [
    ZardNativeSelectDirective,
    ZardButtonComponent,
    NgIcon,
    NgTemplateOutlet,
    A11yModule,
    ZardPopoverDirective,
    ZardPopoverComponent,
    ZardPopoverTitleComponent,
  ],
  viewProviders: [provideIcons({ lucideEllipsisVertical })],
  host: { class: 'inline-flex shrink-0' },
  template: `
    <button
      z-button
      zType="ghost"
      zSize="icon"
      type="button"
      zPopover
      #popover="zPopover"
      zAlign="end"
      [zContent]="settings"
      [zDisabled]="disabled()"
      aria-label="Opcions de la taula"
      i18n-aria-label
    >
      <ng-icon name="lucideEllipsisVertical" size="20" aria-hidden="true" />
    </button>
    <ng-template #settings>
      <z-popover
        class="w-64 max-w-[calc(100vw-2rem)] p-4"
        cdkTrapFocus
        [cdkTrapFocusAutoCapture]="true"
      >
        <h3 z-popover-title class="mb-2" i18n>Opcions de la taula</h3>
        <div class="grid gap-3">
          @if (sorting()) {
            <label class="grid gap-1.5 text-xs font-medium text-muted-foreground"
              ><span i18n>Ordena per</span>
              <select
                z-native-select
                [value]="sortBy()"
                [disabled]="disabled()"
                (change)="sortChange.emit($any($event.target).value)"
              >
                @for (option of options(); track option.value) {
                  <option [value]="option.value">{{ option.label }}</option>
                }
              </select>
            </label>
            <label class="grid gap-1.5 text-xs font-medium text-muted-foreground"
              ><span i18n>Ordre</span>
              <select
                z-native-select
                [value]="descending() ? 'desc' : 'asc'"
                [disabled]="disabled()"
                (change)="directionChange.emit($any($event.target).value === 'desc')"
              >
                <option value="asc" i18n>Ascendent</option>
                <option value="desc" i18n>Descendent</option>
              </select>
            </label>
          }
          <label class="grid gap-1.5 text-xs font-medium text-muted-foreground"
            ><span i18n>Densitat</span>
            <select
              z-native-select
              [value]="density()"
              (change)="densityChange.emit($any($event.target).value)"
            >
              <option value="compact" i18n>Compacta</option>
              <option value="default" i18n>Estàndard</option>
              <option value="comfortable" i18n>Confort</option>
            </select>
          </label>
          @if (actions()) {
            <div class="grid gap-2 border-t pt-3">
              <ng-container [ngTemplateOutlet]="actions()!" />
            </div>
          }
          <button z-button zType="outline" zSize="sm" type="button" (click)="popover.hide()" i18n>
            Tanca
          </button>
        </div>
      </z-popover>
    </ng-template>
  `,
})
export class ListControls {
  readonly sorting = input(true);
  readonly actions = input<TemplateRef<unknown>>();
  readonly options = input.required<SortOption[]>();
  readonly sortBy = input.required<string>();
  readonly descending = input(false);
  readonly disabled = input(false);
  readonly density = input('default');
  readonly sortChange = output<string>();
  readonly directionChange = output<boolean>();
  readonly densityChange = output<string>();
}
@Component({
  selector: 'app-table-pager',
  imports: [
    NgIcon,
    ZardNativeSelectDirective,
    ZardButtonComponent,
    ZardPaginationComponent,
    ZardPaginationContentComponent,
    ZardPaginationItemComponent,
  ],
  viewProviders: [provideIcons({ lucideRefreshCw })],
  host: { class: 'block w-full' },
  template: `<div class="flex w-full flex-wrap items-center justify-between gap-3">
    <div class="flex flex-wrap items-center gap-3 text-xs text-muted-foreground">
      <button
        z-button
        zType="ghost"
        zSize="icon-sm"
        type="button"
        [zDisabled]="disabled()"
        (click)="refresh.emit()"
        aria-label="Actualitza la taula"
        i18n-aria-label
        title="Actualitza la taula"
        i18n-title
      >
        <ng-icon name="lucideRefreshCw" class="size-4" aria-hidden="true" />
      </button>
      <label class="flex items-center gap-2"
        ><span class="whitespace-nowrap" i18n>Files per pàgina</span>
        <select
          z-native-select
          class="w-auto min-w-16"
          [value]="pageSize()"
          [disabled]="disabled()"
          (change)="sizeChange.emit(+$any($event.target).value)"
        >
          <option value="10">10</option>
          <option value="25">25</option>
          <option value="50">50</option>
          <option value="100">100</option>
        </select>
      </label>
      <span role="status">
        @if (disabled()) {
          <span i18n>Carregant…</span>
        } @else if (count()) {
          {{ (page() - 1) * pageSize() + 1 }}–{{ (page() - 1) * pageSize() + count() }}
        } @else {
          <span i18n>Sense resultats</span>
        }
      </span>
    </div>
    <z-pagination
      class="mx-0 w-auto"
      zAriaLabel="Paginació de la taula"
      i18n-zAriaLabel
      [zContent]="navigation"
    />
    <ng-template #navigation
      ><ul z-pagination-content class="flex-wrap">
        <li z-pagination-item>
          <button
            z-button
            zType="ghost"
            zSize="sm"
            type="button"
            [zDisabled]="disabled() || page() === 1"
            (click)="pageChange.emit(1)"
            i18n
          >
            Primera
          </button>
        </li>
        <li z-pagination-item>
          <button
            z-button
            zType="outline"
            zSize="sm"
            type="button"
            [zDisabled]="disabled() || page() === 1"
            (click)="pageChange.emit(page() - 1)"
            i18n
          >
            Anterior
          </button>
        </li>
        <li z-pagination-item>
          <span aria-current="page" class="px-3 text-sm tabular-nums"
            ><span i18n>Pàgina</span> {{ page() }}</span
          >
        </li>
        <li z-pagination-item>
          <button
            z-button
            zType="outline"
            zSize="sm"
            type="button"
            [zDisabled]="disabled() || !hasNext()"
            (click)="pageChange.emit(page() + 1)"
            i18n
          >
            Següent
          </button>
        </li>
      </ul></ng-template
    >
  </div>`,
})
export class TablePager {
  readonly page = input.required<number>();
  readonly pageSize = input.required<number>();
  readonly count = input.required<number>();
  readonly hasNext = input(false);
  readonly disabled = input(false);
  readonly refresh = output<void>();
  readonly pageChange = output<number>();
  readonly sizeChange = output<number>();
}
export const LIST_IMPORTS = [ListControls, TablePager] as const;
