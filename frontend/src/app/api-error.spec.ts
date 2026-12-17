import { HttpErrorResponse } from '@angular/common/http';
import { apiErrorMessage } from './api-error';

it('translates stable conflict and validation codes', () => {
  expect(apiErrorMessage(new HttpErrorResponse({ status: 409 }), 'fallback')).toContain('han canviat');
  expect(apiErrorMessage(new HttpErrorResponse({ status: 400, error: {
    code: 'validation.failed', errors: { TimeZoneId: ['community.timeZone.invalid'] },
  } }), 'fallback')).toBe('La zona horària no és vàlida.');
});

it('explains a missing SEPA key as a server configuration problem without changes', () => {
  const error = new HttpErrorResponse({ status: 503, error: { code: 'sepa.key.unavailable' } });
  expect(apiErrorMessage(error, 'fallback')).toContain('No s’ha desat cap canvi');
});
