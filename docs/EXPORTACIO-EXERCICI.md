# Exportació de l’exercici (P1.2)

Aquest document respon a la P1.2 de l’[auditoria d’arquitectura](AUDITORIA-ARQUITECTURA.md). Les seccions 1 a 4 són l’increment 1: la taula camp → origen → data de referència → permisos, el que es pot reconstruir a PostgreSQL i les llacunes detectades. La secció 5 descriu la descàrrega implementada a l’increment 2.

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

## 5. Increment 2 — descàrrega de l’exercici

Decisions del responsable (P1.2): noms com en el moment del tancament, exercicis oberts exportables com a provisionals, i format i dades personals a criteri tècnic.

### Accés i format

- La ruta és `GET /api/communities/{id}/financial-years/{start}/export`, amb el botó «Exporta l’exercici» a la revisió anual. Si l’exercici és obert, el botó diu «Exporta (provisional)».
- Només hi té accés l’administrador de la comunitat. Qualsevol altre cas (un membre, una altra comunitat o un exercici sense pressupost) retorna `404`.
- La resposta porta `Cache-Control: no-store` i `X-Content-Type-Options: nosniff`.
- El fitxer és un ZIP (`comunitapp-exercici-AAAA-MM-DD[-provisional].zip`) amb sis CSV:
  - UTF-8 amb BOM, separador `;` i totes les cel·les entre cometes;
  - decimals amb coma;
  - dates civils `AAAA-MM-DD` i instants UTC ISO 8601;
  - el text que comença per `= + - @` (després d’espais inicials) porta un apòstrof davant, per protegir el full de càlcul contra la injecció de fórmules.

### Fitxers del ZIP

| Fitxer | Contingut |
|---|---|
| `resum.csv` | Comunitat, període, estat (tancat o provisional), versions del pressupost, acord, qui el va tancar i quan, empremta i totals. |
| `comptes.csv` | Per compte: moviments, pendents, errors, saldo confirmat a la fi i revisió. Nom del compte **en tancar** (`review.Accounts`). |
| `despeses.csv` | ID, data, categoria (nom en tancar), descripció, origen, import i pendent de pagar a la fi. |
| `rebuts.csv` | ID, tipus, versió, finca (nom en tancar), venciment, import i pendent de cobrar a la fi. |
| `moviments.csv` | ID, compte, fila, data, data valor i import de cada moviment del ledger. Sense concepte, referència ni emissor del banc (modalitat estàndard). |
| `traca.csv` | Pagaments de despeses, abonaments de proveïdor, cobraments i devolucions (també les cancel·lades), amb anul·lacions i motiu. Inclou les columnes «Període» (anterior, dins o posterior a l’exercici, segons la data bancària) i «Registrat després del tancament». |

### Regles

- **Font.** Un exercici tancat es llegeix de la instantània desada (revisió i ledger). Un exercici obert es reconstrueix en directe i el fitxer queda marcat com a provisional al nom i al resum. Tota la lectura es fa en una transacció `RepeatableRead`.
- **Absències.** Les dades absents als tancaments antics (ajustos d’exercicis anteriors, origen, saldo o revisió) es mostren com a «No disponible», mai com a zero.
- **Esdeveniments posteriors.** Després del tancament, els fitxers del ledger no canvien. Els esdeveniments posteriors només afegeixen files a `traca.csv`, marcades com a «Posterior a l’exercici» i «Sí».
- **Reproductibilitat.** La data interna de les entrades del ZIP és la fi de l’exercici. Per això, dues exportacions sense canvis són idèntiques byte a byte.
- **Dades personals (modalitat estàndard).** No s’hi inclouen pagadors, IBAN ni dades de contacte. Tampoc el concepte, la referència ni l’emissor del moviment bancari, perquè són text lliure del banc que pot contenir noms o IBAN. El moviment s’identifica pel compte, el número de fila, la data i l’import. La descripció de la despesa sí que hi és: és text comptable revisat per l’administrador.

### Modalitats

| Contingut | Estàndard (implementada) | Detallada (pendent) |
|---|---|---|
| Imports, dates i categories | Sí | Sí |
| Referències internes (ID i fila) | Sí | Sí |
| Conciliacions i traça | Sí | Sí |
| Historial de modificacions (anul·lacions i motius) | Sí | Sí |
| Concepte, referència i emissor bancaris | No | Opcional |
| IBAN complet | No | No |

La modalitat detallada queda pendent de la validació RGPD i de les necessitats de la gestoria. No s’implementarà fins que estigui validada.

### Proves

- `FinanceRepositoryTests.ClosedYearLedgersKeepTheirDetailAndResolveMovementsAfterLaterEvents` (PostgreSQL real) comprova:
  - que l’exportació provisional i la tancada tenen el mateix detall;
  - que els totals quadren amb el detall;
  - l’ajust d’exercici anterior i la protecció de fórmules (`'=SUM(A1)`);
  - que una nova exportació, després del pagament de gener i del canvi de nom de la categoria, és idèntica byte a byte, amb una sola fila posterior a la traça;
  - que cap fitxer conté el concepte ni la referència bancaris;
  - un exercici buit;
  - «No disponible» als tancaments antics;
  - la denegació a un membre i després de revocar l’administració.
- `FinanceHttpTests.HttpFlowRequiresCsrfEurAdministrationAndExplicitReview` comprova la resposta 200 amb el ZIP, el nom provisional i les capçaleres, i els 404 per a un membre, una altra comunitat i un exercici sense pressupost.
- Es van provar tres mutacions al generador, i les proves les van detectar totes: treure la protecció de fórmules, convertir un absent en `0,00` i canviar el límit del període.
- `year-end-review.spec.ts` comprova l’etiqueta provisional, la crida de descàrrega i l’error amb el seu reintent.

Pendent: validar el contingut amb el pilot i amb la gestoria.
