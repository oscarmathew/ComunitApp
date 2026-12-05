import { ZardButtonComponent } from './button';
import { ZardCardImports } from './card';
import { ZardFieldImports } from './field';
import { ZardTableImports } from './table';
import { ZardInputComponent } from './input';
import { ZardNativeSelectDirective } from './native-select';
import { ZardTextareaComponent } from './textarea';
import { ZardAlertComponent } from './alert';
import { ZardBadgeComponent } from './badge';
import { ZardSeparatorComponent } from './separator';

// Official ZardUI source components, shared by the current feature views.
export const UI_IMPORTS = [ZardButtonComponent, ...ZardCardImports, ...ZardFieldImports,
  ...ZardTableImports, ZardInputComponent, ZardNativeSelectDirective, ZardTextareaComponent,
  ZardAlertComponent, ZardBadgeComponent, ZardSeparatorComponent] as const;
