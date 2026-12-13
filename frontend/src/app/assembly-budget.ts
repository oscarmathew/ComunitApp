import { budgetComposition, BudgetPart } from './budget-composition';
import { execution, Period, usage } from './budget-execution';

export interface BudgetEntry extends Period {
  reserveRate: string | null;
  meetingDate: string | null;
  agreement: string | null;
  reason: string | null;
}

export interface BudgetSnapshot {
  entry: BudgetEntry;
  lines: BudgetPart[];
}

export interface PriorBudget extends BudgetSnapshot {
  cutoff: string | null;
  actuals: Parameters<typeof execution>[1];
}

function totals(snapshot: BudgetSnapshot) {
  const values = budgetComposition(snapshot.lines, snapshot.entry.reserveRate, '');
  if (values.error || snapshot.lines.some((line) => line.amount === '')) {
    throw new Error('Invalid budget');
  }
  return values;
}

export function assemblyBudget(current: BudgetSnapshot, previous: PriorBudget | null) {
  const now = totals(current);
  const before = previous && totals(previous);
  const actual = previous && execution(previous.lines, previous.actuals);
  const earlier = new Map(actual?.rows.map((row) => [row.id, row]));
  const planned = new Map(
    now.rows.filter((row) => row.id !== 'reserve').map((row) => [row.id, row]),
  );
  const rows = [...new Set([...planned.keys(), ...earlier.keys()])].map((id) => {
    const part = planned.get(id);
    const prior = earlier.get(id);
    const amount = part?.cents ?? 0n;
    return {
      id,
      name: part?.name ?? prior!.name,
      amount: part?.cents ?? null,
      share: part ? usage(amount, now.total) : null,
      approved: prior && !prior.unplanned ? prior.budget : null,
      spent: previous?.cutoff ? (prior?.spent ?? 0n) : null,
      change: previous ? amount - (prior?.budget ?? 0n) : null,
    };
  });
  return {
    now,
    before,
    rows,
    priorReserve: previous?.entry.reserveRate != null,
    reserveShare: usage(now.reserve, now.total),
    spent: previous?.cutoff ? actual!.spent : null,
    difference: before ? now.total - before.total : null,
  };
}
