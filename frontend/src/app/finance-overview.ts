import { cents, usage } from './budget-execution';

interface Debt {
  count: number;
  amount: string;
}
export interface Overview {
  today: string;
  accounts: { name: string; date: string | null; amount: string | null }[];
  receipts: Debt;
  expenses: Debt;
  flows: { month: string; incoming: string; outgoing: string; pending: number }[];
  budget: {
    start: string;
    end: string;
    version: number;
    planned: string;
    reserve: string | null;
  } | null;
  spendingFrom: string;
  spending: { name: string; amount: string }[];
}

function signed(value: string) {
  return value.startsWith('-') ? -cents(value.slice(1)) : cents(value);
}

const format = new Intl.NumberFormat('ca');
export function money(value: bigint) {
  const n = value < 0n ? -value : value;
  return (
    (value < 0n ? '−' : '') +
    format.format(n / 100n) +
    ',' +
    String(n % 100n).padStart(2, '0') +
    ' €'
  );
}

// Only chart coordinates use floating point. Monetary calculations stay in cents.
function scale(value: bigint, max: bigint) {
  return value > 0n && max > 0n ? Number((value * 10000n) / max) / 100 : 0;
}
export function overview(data: Overview) {
  const accounts = data.accounts.map((item) => ({
    ...item,
    value: item.amount === null ? null : signed(item.amount),
  }));
  const date = accounts[0]?.date;
  const aligned = date && accounts.every((item) => item.date === date && item.value !== null);
  const total = aligned ? accounts.reduce((sum, item) => sum + item.value!, 0n) : null;
  const spending = data.spending.map((item) => ({ name: item.name, amount: signed(item.amount) }));
  const spent = spending.reduce((sum, item) => sum + item.amount, 0n);
  const planned = data.budget ? cents(data.budget.planned) : null;
  const categories = spending.slice(0, 5);
  if (spending.length > 5)
    categories.push({
      name: $localize`Altres partides`,
      amount: spending.slice(5).reduce((sum, item) => sum + item.amount, 0n),
    });
  return {
    ...data,
    accounts,
    total,
    date: aligned ? date : null,
    confirmed: accounts.filter((a) => a.value !== null).length,
    outstanding: cents(data.receipts.amount),
    unpaid: cents(data.expenses.amount),
    spent,
    planned,
    reserve: data.budget?.reserve == null ? null : cents(data.budget.reserve),
    remaining: planned === null ? null : planned - spent,
    used: planned === null ? null : usage(spent, planned),
    width: planned === null ? 0 : spent > planned ? 100 : scale(spent, planned),
    categories: categories.map((item) => ({
      ...item,
      width: scale(item.amount, spent),
      share: usage(item.amount, spent),
    })),
  };
}

export function cashFlow(data: Overview, count: number) {
  const end = new Date(data.today.slice(0, 7) + '-01T00:00:00Z');
  const months = Array.from({ length: count }, (_, index) => {
    const date = new Date(end);
    date.setUTCMonth(end.getUTCMonth() - count + index + 1);
    const key = date.toISOString().slice(0, 10);
    const flow = data.flows.find((item) => item.month === key);
    const incoming = cents(flow?.incoming ?? '0');
    const outgoing = cents(flow?.outgoing ?? '0');
    return {
      key,
      date,
      known: !!flow,
      incoming,
      outgoing,
      net: incoming - outgoing,
      pending: flow?.pending ?? 0,
    };
  });
  const peak = months.reduce(
    (max, m) => [m.incoming, m.outgoing].reduce((a, b) => (a > b ? a : b), max),
    0n,
  );
  const incoming = months.reduce((sum, m) => sum + m.incoming, 0n);
  const outgoing = months.reduce((sum, m) => sum + m.outgoing, 0n);
  const pending = months.reduce((sum, m) => sum + m.pending, 0);
  return {
    incoming,
    outgoing,
    net: incoming - outgoing,
    pending,
    known: months.some((m) => m.known),
    months: months.map((m) => ({
      ...m,
      inHeight: scale(m.incoming, peak),
      outHeight: scale(m.outgoing, peak),
    })),
  };
}
