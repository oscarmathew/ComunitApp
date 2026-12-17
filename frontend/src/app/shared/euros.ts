/** Formats a decimal string from the API (e.g. "-1234.5") as euros without floating-point conversion. */
export function formatEuros(value: string, locale: string) {
  const [whole, fraction = ''] = value.split('.');
  const sign = whole.startsWith('-') ? '−' : '';
  return (
    sign +
    BigInt(whole.replace('-', '')).toLocaleString(locale) +
    ',' +
    fraction.padEnd(2, '0') +
    ' €'
  );
}
