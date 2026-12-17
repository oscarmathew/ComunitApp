# Exportació de l’exercici — inventari de dades (P1.2, increment 1)

Aquest document respon al primer punt de la P1.2 de l’[auditoria d’arquitectura](AUDITORIA-ARQUITECTURA.md). Hi ha la taula camp → origen → data de referència → permisos, el que es pot reconstruir a PostgreSQL i les llacunes que cal decidir abans d’oferir cap descàrrega. No s’hi decideix cap migració, cap format ni cap regla econòmica nova.

Comprovació: `FinanceRepositoryTests.ClosedYearLedgersKeepTheirDetailAndResolveMovementsAfterLaterEvents` (PostgreSQL real).

## 1. Fonts

| Font | Contingut | Mutabilitat |
|---|---|---|
| `financial_year_closures.review` (jsonb) | `YearEndReview` serialitzat: període, versions del pressupost, comptes (moviments, pendents, errors, saldo confirmat i revisió), totals i empremta. | Immutable: el trigger `preserve_year_closure` impedeix `UPDATE` i `DELETE`. |
| `financial_year_closures.ledger` (jsonb) | Detall `YearEndLedger` en el moment del tancament: despeses, rebuts i ID de moviments. | Immutable (mateix trigger). |
| `financial_year_closures` (columnes) | Acord, actor, `recorded_at`, `request_id`, empremta i versió del pressupost. | Immutable. |
| `StatementRows` i `StatementBatches` | Moviment bancari: data, data valor, import, concepte, emissor, referència i estat de revisió. | Immutables, excepte el pas únic des de `Pending` i l’esborrat traçat d’un lot sencer pendent. Un exercici tancat no té files pendents (`CanClose`) i no admet insercions noves (`P4701`). |
| `expense_payments` / `expense_payment_reversals` | Enllaç fila de càrrec → despesa, amb import, actor i `recorded_at`. | Immutables. Les anul·lacions s’afegeixen com a files noves i es bloquegen si el càrrec és d’un exercici tancat. |
| `payment_allocations` / `payment_reversals` / `bank_returns` | Enllaç fila d’abonament → rebut, amb anul·lacions i devolucions. | Immutables, excepte la cancel·lació d’una devolució. Es bloquegen si la fila bancària és d’un exercici tancat. |
| `supplier_credits` / `supplier_credit_reversals` | Abonaments de proveïdor, amb `prior_year` per als ajustos d’exercicis anteriors. | Immutables. L’abonament s’imputa a l’exercici de la seva fila bancària. |
| `expense_corrections`, `ordinary_receipt_changes`, versions d’`assessment_receipts` | Rectificacions amb motiu, actor i `recorded_at`. | Immutables. Es bloquegen si la despesa o el rebut són d’un exercici tancat. |
| `ExpenseCategories`, `Properties`, `BankAccounts` | Noms actuals. | **Mutables.** El nom vigent pot diferir del nom en tancar. |

## 2. Taula de camps

Permís de lectura actual, per a totes les files: administrador de la comunitat (`comunitapp_can_administer`). Si no hi té accés o la comunitat és una altra, la resposta és `404`. Cap altre rol té lectura anual avui.

### Resum

| Camp | Origen | Data de referència |
|---|---|---|
| Inici i fi de l’exercici | `review.Start`, `review.End` | Pressupost aprovat |
| Versió aprovada i última versió | `review.ApprovedVersion`, `review.LatestVersion` | Tancament |
| Acord, responsable i data del tancament | `financial_year_closures.agreement`, `actor`, `recorded_at` | `recorded_at` (instant UTC) |
| Empremta | `financial_year_closures.fingerprint` | Tancament |
| Despeses, pendent de pagar, emès i pendent de cobrar | `review.Totals.*` | Fi de l’exercici (pagaments i devolucions amb data bancària ≤ fi) |
| Ajustos d’exercicis anteriors | `review.Totals.PriorAdjustments` | Fi de l’exercici. **Absent** als tancaments anteriors a `b0d3696`. |
| Comptes: moviments, pendents, errors i saldo confirmat | `review.Accounts[*]` | Fi de l’exercici. El saldo és `null` si no hi havia tancament de tresoreria a la data final. |

### Despeses (`ledger.expenses[*]`)

| Camp | Origen | Data de referència |
|---|---|---|
| `id`, `date`, `amount`, `description` | `expense_report_entries` (despeses vigents i abonaments de proveïdor) | Data de la despesa o de la fila d’abonament |
| `category`, `name` | ID de categoria i **nom en tancar** | Tancament |
| `origin` | `Manual`, `Statement`, `SupplierCredit` o `PriorAdjustment`. **Absent** als tancaments anteriors a `b0d3696`. | — |
| `remaining` | Import menys pagaments amb data bancària ≤ fi; 0 en abonaments | Fi de l’exercici |

### Rebuts (`ledger.receipts[*]`)

| Camp | Origen | Data de referència |
|---|---|---|
| `id`, `kind`, `version`, `due_date`, `amount` | `issued_receipts` (darrera versió vigent, sense anul·lats) | Venciment |
| `property`, `property_name` | ID i nom de la finca **en tancar** | Tancament |
| `remaining` | Import menys cobraments no anul·lats amb data bancària ≤ fi i sense devolució amb data ≤ fi | Fi de l’exercici |

El ledger no desa el pagador (`payer_name`), la referència del rebut ni el compte de cobrament.

### Moviments (`ledger.movements[*]`)

El ledger només desa l’ID dels moviments no ignorats del període. La resta es reconstrueix des de `StatementRows`, que és immutable: data, data valor, import, concepte, emissor, referència, estat, nota i qui els ha revisat. El compte s’obté a través del lot, i el nom del compte és el vigent.

### Traça i esdeveniments posteriors

| Fet | Origen | Com se separa |
|---|---|---|
| Pagament de despesa | `expense_payments` + data de la fila bancària | Data bancària > fi: posterior al tancament |
| Cobrament o devolució de rebut | `payment_allocations`, `payment_reversals`, `bank_returns` + data bancària | Mateix criteri |
| Ajust d’exercici anterior | `supplier_credits.prior_year` en un exercici posterior | Pertany a l’exercici de la seva fila bancària |
| Rectificació de despesa o rebut | `expense_corrections`, `ordinary_receipt_changes`, `assessment_receipts` | Bloquejada si afecta un exercici tancat |

## 3. Resultat de la comprovació a PostgreSQL

La prova tanca tres exercicis i hi afegeix esdeveniments posteriors. Els exercicis són:

- un de buit;
- un amb una factura de 30 € pagada;
- un amb un abonament de 5 € com a ajust de l’exercici anterior i una factura de 20 € pagada 10 € al desembre.

Els esdeveniments posteriors són un pagament de 10 € al gener i el canvi de nom de la categoria. La prova verifica el següent:

1. La suma del detall desat és igual als totals desats a cada exercici: despeses, pendent, emès, cobrable i ajustos.
2. El pendent de pagar del desembre continua sent 10,00 € després del pagament de gener.
3. Tots els ID de moviment es resolen a una fila de la mateixa comunitat dins del període.
4. El nom de categoria desat continua sent el del tancament, encara que l’actual hagi canviat.
5. El pagament posterior és identificable per la data bancària.
6. Un exercici buit desa `null` JSON, no `[]`, a `expenses` i `movements`, i els totals són `0.00`.
7. Un tancament amb el format anterior, sense `PriorAdjustments`, es llegeix com a absent (`null`) i no com a zero. Al detall, en canvi, la suma per origen dona `0.00`, perquè `origin` no existeix. L’exportació no pot deduir un zero d’aquesta absència.
8. Un usuari sense administració no pot llegir els tancaments (`404`).

## 4. Llacunes (per decidir abans de la descàrrega)

1. **Moviments només per ID.** El detall es pot reconstruir perquè les files són immutables, però no forma part de l’instantània ni de l’empremta. Opcions: llegir-lo en directe (opció actual) o desar-lo en tancaments futurs. No cal cap migració per llegir-lo.
2. **Noms mutables.** Categoria i finca estan congelades al ledger. El nom del compte bancari, no. Cal decidir si l’exportació mostra el nom en tancar, el vigent o tots dos.
3. **Tancaments antics.** No tenen `origin` ni `PriorAdjustments`. L’exportació ha de mostrar-los com a «no disponible», no com a zero.
4. **Exercicis oberts.** No hi ha instantània, i el resultat pot canviar. L’auditoria prioritza els exercicis tancats.
5. **Dades personals.** El ledger no inclou pagadors, IBAN ni dades de contacte. Afegir el pagador o la referència del rebut requereix la validació del pilot (RGPD).
6. **Relació moviment → despesa o rebut.** No és al ledger. Es reconstrueix des de les taules de pagaments, totes amb actor i `recorded_at`.

## 5. Següent increment (pendent de validació)

Proposta de fitxer: resum, despeses, rebuts, moviments i traça, amb els esdeveniments posteriors separats. Abans d’implementar la descàrrega cal validar amb el pilot els camps, el format i les dades personals.
