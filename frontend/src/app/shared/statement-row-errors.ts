export function statementRowError(code: string) {
  return (
    {
      'statement.cell.formula': $localize`La fila conté una fórmula en una columna seleccionada; cal un valor sense fórmula`,
      'statement.cell.invalid': $localize`Una cel·la seleccionada conté un error o un tipus no admès`,
      'statement.date.invalid': $localize`Data no vàlida`,
      'statement.valueDate.invalid': $localize`Data valor no vàlida`,
      'statement.amount.invalid': $localize`Import no vàlid: EUR amb un màxim de 2 decimals`,
      'statement.currency.invalid': $localize`Moneda diferent d’EUR`,
      'statement.columns.inconsistent': $localize`Nombre de columnes diferent de la capçalera`,
      'statement.columns.missing': $localize`Falten columnes`,
      'statement.description.invalid': $localize`Concepte buit o massa llarg`,
      'statement.reference.invalid': $localize`Referència massa llarga`,
      'statement.emitter.invalid': $localize`Emissor massa llarg`,
    }[code] ?? $localize`Fila no vàlida; revisa la correspondència de columnes.`
  );
}
