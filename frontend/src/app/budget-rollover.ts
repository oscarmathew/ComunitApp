import { BudgetPart } from './budget-composition';
import { applicable, Period } from './budget-execution';

export function nextStart(end: string) {
  const date = new Date(end + 'T00:00:00Z');
  date.setUTCDate(date.getUTCDate() + 1);
  return date.toISOString().slice(0, 10);
}

export function previousApproval(entries: Period[], start: string) {
  const prior = entries.find((entry) => nextStart(entry.end) === start);
  return prior && applicable(entries, prior.start, prior.end);
}

export interface PreviousSpending {
  categories: { id: string; total: string }[];
}

export function rollover(
  categories: BudgetPart[],
  lines: BudgetPart[],
  spending: PreviousSpending | null,
) {
  const byId = new Map(categories.map((category) => [category.id, category]));
  const approved = new Map(lines.map((line) => [line.id, line.amount]));
  const actual = new Map(spending?.categories.map((row) => [row.id, row.total]));
  const parts: BudgetPart[] = [];
  const unavailable: string[] = [];
  for (const line of lines) {
    const current = byId.get(line.id);
    if (current) parts.push({ ...current, amount: line.amount });
    else unavailable.push(line.name);
  }
  const extra = categories.filter((row) => actual.has(row.id) && !approved.has(row.id));
  return { parts, approved, actual, unavailable, extra };
}
