/** Formats audit instants in the community zone, with an explicit UTC fallback. */
export function communityClock(locale: string, zone: string | undefined) {
  const options: Intl.DateTimeFormatOptions = {
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  };
  try {
    return {
      zone: zone || 'UTC',
      formatter: new Intl.DateTimeFormat(locale, { ...options, timeZone: zone || 'UTC' }),
    };
  } catch {
    return {
      zone: 'UTC',
      formatter: new Intl.DateTimeFormat(locale, { ...options, timeZone: 'UTC' }),
    };
  }
}
