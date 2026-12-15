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
  skipRows?: number;
}
export interface StatementLayoutSuggestion {
  mapping: StatementMapping | null;
  confidence: 'high' | 'medium' | 'low' | 'none';
  headers: string[];
  previewRows: string[][];
  warnings: string[];
}
// Fixed layout offered when a bank file cannot be read automatically.
export const STATEMENT_TEMPLATE_FILE = 'plantilla-extracte.csv';
export const STATEMENT_TEMPLATE_CSV =
  '\uFEFFData;Concepte;Import;Referència\r\n2025-01-31;Exemple de concepte;-120.50;REF-001\r\n';
export const STATEMENT_TEMPLATE_MAPPING: StatementMapping = {
  delimiter: ';',
  dateFormat: 'yyyy-MM-dd',
  decimalSeparator: '.',
  dateColumn: 0,
  descriptionColumn: 1,
  amountColumn: 2,
  debitColumn: null,
  creditColumn: null,
  referenceColumn: 3,
  valueDateColumn: null,
  currencyColumn: null,
  outflowsAreNegative: true,
  hasHeader: true,
};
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
  const skipRows = m.skipRows ?? 0;
  return (
    Number.isInteger(skipRows) &&
    skipRows >= 0 &&
    skipRows <= 1000 &&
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
