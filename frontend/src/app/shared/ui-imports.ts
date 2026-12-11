import { ZardButtonComponent } from './button';
import {
  ZardCardComponent,
  ZardCardHeaderComponent,
  ZardCardContentComponent,
  ZardCardFooterComponent,
} from './card';
import {
  ZardFieldComponent,
  ZardFieldLabelComponent,
  ZardFieldDescriptionComponent,
  ZardFieldErrorComponent,
} from './field';
import {
  ZardTableComponent,
  ZardTableHeaderComponent,
  ZardTableBodyComponent,
  ZardTableRowComponent,
  ZardTableHeadComponent,
  ZardTableCellComponent,
} from './table';
import { ZardInputComponent } from './input';
import { ZardNativeSelectDirective } from './native-select';
import { ZardTextareaComponent } from './textarea';
import { ZardAlertComponent } from './alert';
import { ZardBadgeComponent } from './badge';
import { FormModalComponent } from './form-modal/form-modal.component';

// Only the official standalone components used by the current feature views.
export const UI_IMPORTS = [
  ZardButtonComponent,
  ZardCardComponent,
  ZardCardHeaderComponent,
  ZardCardContentComponent,
  ZardCardFooterComponent,
  ZardFieldComponent,
  ZardFieldLabelComponent,
  ZardFieldDescriptionComponent,
  ZardFieldErrorComponent,
  ZardTableComponent,
  ZardTableHeaderComponent,
  ZardTableBodyComponent,
  ZardTableRowComponent,
  ZardTableHeadComponent,
  ZardTableCellComponent,
  ZardInputComponent,
  ZardNativeSelectDirective,
  ZardTextareaComponent,
  ZardAlertComponent,
  ZardBadgeComponent,
  FormModalComponent,
] as const;
