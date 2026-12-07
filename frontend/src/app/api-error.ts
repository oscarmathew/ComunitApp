/// <reference types="@angular/localize" />
import { HttpErrorResponse } from '@angular/common/http';

export function apiErrorMessage(error: unknown, fallback: string): string {
  if (!(error instanceof HttpErrorResponse)) return fallback;
  if (error.status === 409 || error.error?.code === 'resource.conflict') {
    return $localize`Les dades han canviat. Recarrega-les abans de tornar a desar.`;
  }
  if (error.error?.code === 'validation.failed') {
    const codes = Object.values(error.error.errors ?? {}).flat();
    if (codes.includes('expenseCategory.name.duplicate'))
      return $localize`Ja hi ha una categoria amb aquest nom en aquesta comunitat.`;
    if (codes.includes('expenseCategory.name.invalid'))
      return $localize`Revisa el nom de la categoria. Màxim 100 caràcters.`;
    if (codes.includes('community.timeZone.invalid'))
      return $localize`La zona horària no és vàlida.`;
    if (codes.includes('property.name.invalid') || codes.includes('community.name.invalid')) {
      return $localize`Revisa el nom i la seva longitud.`;
    }
    if (codes.includes('property.kind.invalid')) return $localize`El tipus de finca no és vàlid.`;
  }
  return fallback;
}
