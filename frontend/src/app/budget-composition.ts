export interface BudgetPart {
  id: string;
  name: string;
  amount: string;
}

function scaledInteger(text: string, precision: number, maxDigits: number): bigint | null {
  const match = /^(\d+)(?:[.,](\d+))?$/u.exec(text);
  if (!match || match[0] !== text || match[1].length > maxDigits) return null;
  const fraction = match[2] ?? '';
  if (fraction.length > precision) return null;
  return BigInt(match[1] + fraction.padEnd(precision, '0'));
}

// Positive ratios, rounded once to the nearest integer; ties go up.
function roundedRatio(numerator: bigint, denominator: bigint): bigint {
  return (2n * numerator + denominator) / (2n * denominator);
}

export function budgetComposition(
  parts: BudgetPart[],
  reserveRate: string | null,
  reserveLabel: string,
) {
  const rows: { id: string; name: string; cents: bigint }[] = [];
  let subtotal = 0n;
  for (const part of parts) {
    if (part.amount === '') continue;
    const cents = scaledInteger(part.amount, 2, 26);
    if (cents === null) return { error: 'amount' as const };
    subtotal += cents;
    rows.push({ id: part.id, name: part.name, cents });
  }
  let reserve = 0n;
  if (reserveRate !== null) {
    const rate = scaledInteger(reserveRate, 6, 3);
    if (rate === null || rate > 100_000_000n) return { error: 'rate' as const };
    reserve = roundedRatio(subtotal * rate, 100_000_000n);
    rows.push({ id: 'reserve', name: reserveLabel, cents: reserve });
  }
  const total = subtotal + reserve;
  return {
    subtotal,
    total,
    reserve,
    rows: rows.map((row) => ({
      ...row,
      percent: total ? Number(roundedRatio(row.cents * 10_000n, total)) / 100 : 0,
    })),
  };
}
