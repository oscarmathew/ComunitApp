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
| `ExpenseCategories`, `Properties`, `BankAccounts` | Noms actuals. | **Mutables.** El nom vigent pot diferir del nom en tancar. Els noms en tancar es conserven a la instantània: categoria i finca al ledger, i compte a `review.Accounts`. |

## 2. Taula de camps

Permís de lectura actual, per a totes les files: administrador de la comunitat (`comunitapp_can_administer`). Si no hi té accés o la comunitat és una altra, la resposta és `404`. Cap altre rol té lectura anual avui.

### Resum

| Camp | Origen | Data de referència |
|---|---|---|
| Inici i fi de l’exercici | `review.Start`, `review.End` | Pressupost aprovat |
| Versió aprovada i última versió | `review.ApprovedVersion`, `review.LatestVersion` | Tancament |
| Acord, responsable i data del tancament | `financial_year_closures.agreement`, `actor`, `recorded_at` | `recorded_at` (instant UTC). La modalitat estàndard només exporta la data; l’acord i el responsable no hi surten. |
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

El ledger només desa l’ID dels moviments no ignorats del període. La resta es reconstrueix des de `StatementRows`, que és immutable: data, data valor, import, concepte, emissor, referència, estat, nota i qui els ha revisat. El compte s’obté a través del lot. El nom del compte d’un exercici tancat és el desat a `review.Accounts` en tancar; el d’un exercici obert, el vigent.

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
2. **Noms mutables.** Categoria i finca estan congelades al ledger, i el nom del compte a `review.Accounts`. Resolt a l’increment 2: l’exportació mostra el nom en tancar.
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

### Fitxers del ZIP (modalitat estàndard)

Llista explícita de camps. Cap fitxer conté text lliure: ni conceptes, referències o emissors bancaris, ni descripcions de despeses, ni motius, ni l’acord de tancament, ni noms de persones (pagadors, qui va tancar, actors).

| Fitxer | Camps |
|---|---|
| `resum.csv` | Comunitat (nom **vigent en exportar**), modalitat, inici, fi, estat (tancat o provisional), versions del pressupost, instant del tancament, empremta de la revisió i el seu abast, regla dels moviments, regla dels errors sense data, regla de la traça i totals. |
| `comptes.csv` | Compte (nom **en tancar**, de `review.Accounts`), moviments, pendents, errors, errors sense data, saldo confirmat a la fi i revisió del saldo. |
| `despeses.csv` | ID, data, categoria (nom en tancar), origen, import i pendent de pagar a la fi. Sense descripció, també a les despeses antigues sense origen. |
| `rebuts.csv` | ID, tipus, versió, finca (nom en tancar), venciment, import i pendent de cobrar a la fi. |
| `moviments.csv` | ID, compte, fila, data, data valor, import, estat («Vàlid» o «Amb error») i codis d’error tècnics. |
| `traca.csv` | ID de l’esdeveniment, acció («Registre» o «Anul·lació»), tipus, moviment, data bancària, període, destí i el seu ID, si el destí és al ZIP, línia afectada i si és al ZIP, operació d’origen, import, instant de registre i si és posterior al tancament. |

### Regles

- **Font.** Un exercici tancat es llegeix de la instantània desada (revisió i ledger). Un exercici obert es reconstrueix en directe i el fitxer queda marcat com a provisional al nom i al resum. Tota la lectura es fa en una transacció `RepeatableRead`.
- **Absències.** Les dades absents als tancaments antics (ajustos d’exercicis anteriors, origen, saldo o revisió) es mostren com a «No disponible», mai com a zero.
- **Moviments i errors.** `moviments.csv` conté les files no ignorades amb data dins de l’exercici. Les «Vàlid» són els moviments de `comptes.csv`; les «Amb error» són els errors i porten els codis tècnics (mai el text de l’extracte). No s’han de sumar com a moviments. Les files amb error sense data no es poden assignar a cap exercici: no surten a `moviments.csv` i només es compten a «Errors sense data».
- **Traça.** Pagaments de despeses, abonaments de proveïdor, cobraments i devolucions, també les cancel·lades. Cada esdeveniment té una fila «Registre» i, si s’ha anul·lat o cancel·lat, una fila «Anul·lació» amb el mateix ID i el seu propi instant. «Registrat després del tancament» es calcula per fila. Els enllaços es reconstrueixen per ID:
  - «Destí» i «ID destí»: la despesa o el rebut afectat, encara que sigui d’un altre exercici («Destí inclòs al ZIP» = «No»);
  - «Línia afectada»: la línia de `despeses.csv` o `rebuts.csv`; en un abonament de proveïdor és l’ID de l’abonament, que distingeix dos abonaments del mateix import a la mateixa factura;
  - «Operació d’origen»: en una devolució, el cobrament concret que retorna.
- **Període.** La data bancària determina el període (anterior, dins o posterior a l’exercici) i és independent de l’instant de registre.
- **Esdeveniments posteriors.** Després del tancament, els fitxers del ledger no canvien. Els esdeveniments posteriors i les anul·lacions només afegeixen files a `traca.csv`; les files anteriors es mantenen iguals.
- **Empremta.** L’empremta de la revisió cobreix comptes, totals i línies de despeses i rebuts desats en tancar. No és una suma de control del ZIP: el nom de la comunitat, el detall dels moviments i la traça es llegeixen en exportar.
- **Reproductibilitat.** Cal distingir dues garanties:
  - *Totals històrics*: un exercici tancat sempre reprodueix els totals i les línies desats, encara que hi hagi pagaments posteriors o canvis de nom de categories, finques o comptes.
  - *Identitat byte a byte*: dues exportacions només són idèntiques si cap font ha canviat (nom de la comunitat, traça i moviments inclosos). La data interna de les entrades del ZIP és la fi de l’exercici, limitada a l’interval admès pel format ZIP (1980-01-01 a 2107-12-31); els CSV conserven les dates reals.
- **Dades personals (modalitat estàndard).** No s’hi inclou cap camp de text lliure ni cap nom de persona: ni pagadors, ni IBAN, ni dades de contacte, ni el concepte, la referència o l’emissor bancaris, ni la descripció de la despesa (que pot copiar el concepte bancari), ni motius, ni l’acord, ni qui va tancar. El moviment s’identifica pel compte, el número de fila, la data i l’import.
- **Límit residual.** Els noms de la comunitat, dels comptes, de les categories i de les finques són etiquetes de configuració que defineix l’administrador. Si algú hi escrivís un nom de persona o un IBAN, apareixeria al ZIP. Cal mantenir-les com a etiquetes descriptives.

### Modalitats

| Contingut | Estàndard (implementada) | Detallada (pendent) |
|---|---|---|
| Imports, dates i categories | Sí | Sí |
| Referències internes (ID i fila) | Sí | Sí |
| Conciliacions i traça | Sí | Sí |
| Historial de modificacions (registres i anul·lacions) | Sí | Sí |
| Motius, acord de tancament i descripcions de despeses | No | Opcional |
| Noms de persones (qui va tancar, actors, pagadors) | No | Per decidir |
| Concepte, referència i emissor bancaris | No | Opcional |
| IBAN complet | No | No |

La modalitat detallada queda pendent de la validació RGPD i de les necessitats de la gestoria. No s’implementarà fins que estigui validada.

### Proves

- `FinanceRepositoryTests.ClosedYearLedgersKeepTheirDetailAndResolveMovementsAfterLaterEvents` (PostgreSQL real) comprova:
  - que l’exportació provisional i la tancada tenen el mateix detall;
  - que els totals quadren amb el detall;
  - l’ajust d’exercici anterior i la protecció de fórmules (`'=SUM(A1)`);
  - que una nova exportació, després del pagament de gener i del canvi de nom de la categoria, conserva els fitxers del ledger i les files anteriors de la traça, amb una sola fila posterior;
  - que dues exportacions seguides sense canvis a les fonts són idèntiques byte a byte;
  - que un abonament d’exercici anterior enllaça la factura d’un altre exercici («Destí inclòs al ZIP» = «No») i la seva pròpia línia («Sí»);
  - que cap fitxer conté el concepte, la referència ni l’acord de tancament;
  - un exercici buit;
  - «No disponible» als tancaments antics;
  - la denegació a un membre i després de revocar l’administració.
- `YearEndExportTests` (E1–E4 i E6):
  - `StandardExportOmitsEveryFreeTextFieldAndKeepsEachLinkAndErrorRowIdentifiable` (PostgreSQL real): un marcador diferent a cada camp de text lliure (concepte, referència, emissor, descripció de despesa creada des de l’extracte, motius d’anul·lació i de devolució, nota de revisió) i cap apareix als sis CSV descomprimits, capçaleres incloses; tampoc pagadors, titulars ni IBAN. Dos abonaments iguals a la mateixa factura es distingeixen per la línia; una devolució entre dos cobraments parcials identifica el cobrament d’origen; cada anul·lació té la seva fila; les files amb error porten estat i codis, i els recomptes de `comptes.csv` quadren amb el detall provisional.
  - `AnUndoAfterClosureAddsItsOwnRowAndLeavesTheRegistrationUnchanged`: un registre anterior al tancament es manté «No» i l’anul·lació posterior afegeix una fila «Sí».
  - `ZipEntryTimesStayInRangeWhileTheCsvKeepsTheRealDates`: anys 1979, 2108 i 2027.
- `FinanceHttpTests.HttpFlowRequiresCsrfEurAdministrationAndExplicitReview` comprova la resposta 200 amb el ZIP, el nom provisional i les capçaleres, i els 404 per a un membre, una altra comunitat i un exercici sense pressupost.
- Es van provar tres mutacions al generador, i les proves les van detectar totes: treure la protecció de fórmules, convertir un absent en `0,00` i canviar el límit del període.
- `year-end-review.spec.ts` comprova l’etiqueta provisional, la crida de descàrrega i l’error amb el seu reintent. També comprova que el navegador desa el nom que envia el servidor a `Content-Disposition` (si un altre administrador tanca l’exercici mentre la pantalla el mostra obert, el fitxer es diu tancat), el nom alternatiu quan no n’hi ha, i que només s’accepten noms simples (sense rutes, fitxers ocults ni codificacions invàlides). No s’ha verificat en un navegador real.

Pendent: validar el contingut amb el pilot i amb la gestoria. La modalitat detallada no s’implementa fins aleshores.


## Altres ingressos · increment P1.3

El ZIP estàndard incorpora altres-ingressos.csv amb ID, moviment, data i import.
El total es conserva a la revisió del tancament, separat dels rebuts emesos i de
les despeses. La traça inclou registres i anul·lacions. Els tancaments anteriors
a l’increment mostren «No disponible» al total d’altres ingressos i un CSV nou
sense línies, perquè el detall no es va congelar. Vegeu [ADR 0055](adr/0055-altres-ingressos.md).
