import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

/** Formats an API civil date without interpreting it in the browser's time zone. */
@Pipe({ name: 'civilDate' })
export class CivilDatePipe implements PipeTransform {
  private readonly formatter = new Intl.DateTimeFormat(inject(LOCALE_ID), {
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    timeZone: 'UTC',
  });

  transform(value: string | null | undefined): string {
    if (!value) return '';
    const [year, month, day] = value.split('-').map(Number);
    const date = new Date(0);
    date.setUTCFullYear(year, month - 1, day);
    return this.formatter.format(date);
  }
}
