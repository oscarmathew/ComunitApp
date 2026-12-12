export interface StatementMapping {
  delimiter: string;
  dateFormat: string;
  decimalSeparator: string;
  dateColumn: number;
  descriptionColumn: number;
  amountColumn: number | null;
  debitColumn: number | null;
  creditColumn: number | null;
  referenceColumn: number | null;
  valueDateColumn: number | null;
  currencyColumn: number | null;
  emitterColumn?: number | null;
  outflowsAreNegative: boolean;
  hasHeader: boolean;
}
export function validStatementMapping(m: StatementMapping): boolean {
  const columns = [
    m.dateColumn,
    m.descriptionColumn,
    m.amountColumn,
    m.debitColumn,
    m.creditColumn,
    m.referenceColumn,
    m.valueDateColumn,
    m.currencyColumn,
    m.emitterColumn ?? null,
  ].filter((c): c is number => c !== null);
  return (
    [';', ',', '\t'].includes(m.delimiter) &&
    ['.', ','].includes(m.decimalSeparator) &&
    ['dd/MM/yyyy', 'yyyy-MM-dd', 'MM/dd/yyyy', 'dd-MM-yyyy'].includes(m.dateFormat) &&
    columns.every((c) => Number.isInteger(c) && c >= 0 && c < 100) &&
    new Set(columns).size === columns.length &&
    (m.amountColumn !== null
      ? m.debitColumn === null && m.creditColumn === null
      : m.debitColumn !== null && m.creditColumn !== null)
  );
}
