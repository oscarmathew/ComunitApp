import type { BudgetPart } from './budget-composition';

interface Actual {
  id: string;
  name: string;
  total: string;
  count: number;
}

export function cents(value: string) {
  if (!/^\d+([.]\d{1,2})?$/.test(value)) throw new Error('Invalid EUR amount');
  const [whole, fraction = ''] = value.split('.');
  return BigInt(whole + fraction.padEnd(2, '0'));
}

export function usage(spent: bigint, planned: bigint): string | null {
  if (planned <= 0n) return null;
  if (spent < 0n) return `−${usage(-spent, planned)}`;
  const hundredths = (spent * 10000n + planned / 2n) / planned;
  return (
    new Intl.NumberFormat('ca').format(hundredths / 100n) +
    ',' +
    String(hundredths % 100n).padStart(2, '0') +
    ' %'
  );
}

export function execution(lines: BudgetPart[], actuals: Actual[]) {
  const planned = new Map(lines.map((line) => [line.id, line]));
  const actual = new Map(actuals.map((row) => [row.id, row]));
  const rows = [...new Set([...planned.keys(), ...actual.keys()])].map((id) => {
    const line = planned.get(id);
    const expense = actual.get(id);
    const budget = cents(line?.amount ?? '0');
    const value = expense?.total ?? '0';
    const spent = value.startsWith('-') ? -cents(value.slice(1)) : cents(value);
    return {
      id,
      name: line?.name ?? expense!.name,
      unplanned: !line,
      count: expense?.count ?? 0,
      budget,
      spent,
      balance: budget - spent,
      percent: usage(spent, budget),
      width: spent <= 0n ? 0 : spent >= budget ? 100 : Number((spent * 10000n) / budget) / 100,
    };
  });
  const budget = rows.reduce((sum, row) => sum + row.budget, 0n);
  const spent = rows.reduce((sum, row) => sum + row.spent, 0n);
  return { rows, budget, spent, balance: budget - spent, percent: usage(spent, budget) };
}

export function elapsed(start: string, end: string, cutoff: string) {
  const days = (date: string) => Date.parse(date) / 86400000;
  return Math.round((1000 * (days(cutoff) - days(start) + 1)) / (days(end) - days(start) + 1)) / 10;
}

export interface Period {
  start: string;
  end: string;
  version: number;
  approved: boolean;
  effectiveFrom: string | null;
}

export function applicable(entries: Period[], start: string, cutoff: string) {
  return entries
    .filter((e) => e.start === start && e.approved && e.effectiveFrom && e.effectiveFrom <= cutoff)
    .sort((a, b) => b.version - a.version)[0];
}
