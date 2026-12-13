import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';

import { ZardDialogImports } from '../dialog/dialog.imports';
import { ZardSheetImports } from '../sheet/sheet.imports';

const DESKTOP_QUERY = '(min-width: 768px)';

/** Official ZardUI Dialog on desktop and bottom Sheet on mobile for create/edit forms. */
@Component({
  selector: 'app-form-modal',
  imports: [NgTemplateOutlet, ...ZardDialogImports, ...ZardSheetImports],
  template: `
    <ng-template #body><ng-content /></ng-template>
    @if (desktop()) {
      <z-dialog
        [zVisible]="open()"
        [zDismissible]="!busy()"
        (zVisibleChange)="visibleChange($event)"
        zWidth="min(42rem, calc(100vw - 2rem))"
        [class]="wide() ? 'max-h-[90vh] overflow-y-auto sm:max-w-2xl' : 'max-h-[90vh] overflow-y-auto'"
      >
        <z-dialog-header>
          <z-dialog-title>{{ title() }}</z-dialog-title>
          @if (description()) {
            <z-dialog-description>{{ description() }}</z-dialog-description>
          }
        </z-dialog-header>
        <ng-container [ngTemplateOutlet]="body" />
      </z-dialog>
    } @else {
      <z-sheet
        [zVisible]="open()"
        [zDismissible]="!busy()"
        (zVisibleChange)="visibleChange($event)"
        zSide="bottom"
        class="max-h-[90vh] overflow-y-auto p-4"
      >
        <z-sheet-header>
          <z-sheet-title>{{ title() }}</z-sheet-title>
          @if (description()) {
            <z-sheet-description>{{ description() }}</z-sheet-description>
          }
        </z-sheet-header>
        <ng-container [ngTemplateOutlet]="body" />
      </z-sheet>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { style: 'display: contents' },
})
export class FormModalComponent {
  readonly open = input(false);
  readonly busy = input(false);
  readonly wide = input(false);
  readonly title = input.required<string>();
  readonly description = input<string>('');
  /** Emitted when the user dismisses the modal (Escape, mask or close button). */
  readonly closed = output<void>();

  protected readonly desktop = signal(true);

  constructor() {
    const media =
      typeof window !== 'undefined' && window.matchMedia ? window.matchMedia(DESKTOP_QUERY) : null;
    if (media) {
      this.desktop.set(media.matches);
      const listener = (event: MediaQueryListEvent) => this.desktop.set(event.matches);
      media.addEventListener('change', listener);
      inject(DestroyRef).onDestroy(() => media.removeEventListener('change', listener));
    }
  }

  protected visibleChange(visible: boolean): void {
    if (!visible && this.open()) this.closed.emit();
  }
}
