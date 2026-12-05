import { HttpErrorResponse } from '@angular/common/http';
import { apiErrorMessage } from './api-error';

it('translates stable conflict and validation codes', () => {
  expect(apiErrorMessage(new HttpErrorResponse({ status: 409 }), 'fallback')).toContain('han canviat');
  expect(apiErrorMessage(new HttpErrorResponse({ status: 400, error: {
    code: 'validation.failed', errors: { TimeZoneId: ['community.timeZone.invalid'] },
  } }), 'fallback')).toBe('La zona horària no és vàlida.');
});
