import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CivilDatePipe } from './civil-date.pipe';

it('keeps civil dates on the same day across daylight saving boundaries', () => {
  TestBed.configureTestingModule({ providers: [{ provide: LOCALE_ID, useValue: 'ca' }] });
  const pipe = TestBed.runInInjectionContext(() => new CivilDatePipe());
  expect(pipe.transform('2026-03-29')).toBe('29/03/2026');
  expect(pipe.transform('2026-10-25')).toBe('25/10/2026');
  expect(pipe.transform(null)).toBe('');
});
