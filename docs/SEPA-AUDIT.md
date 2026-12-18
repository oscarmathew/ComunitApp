# Auditoria tècnica SEPA després del 5.4

Revisió de `9195241` amb dades fictícies. **Recomanació de bloquejar el pilot real fins a resoldre A1 i A2** i repetir el circuit complet. Es pot continuar desenvolupant i simulant. Febrer de 2027 és la primera finestra possible, subjecta a autorització explícita i a les comprovacions del banc escollit.

## A1 · Alta · Es pot generar una quota impossible de conciliar després de canviar de compte

1. Emet una quota ordinària associada al compte A i prepara també una derrama sense aquesta restricció.
2. Canvia el perfil creditor al compte B abans de preparar el lot. Conserva mandats vigents i genera les dues ordres.
3. Importa un abonament fictici a B. La derrama apareix entre les candidates. La quota queda fora i la imputació directa retorna conflicte.

El filtre de [candidats](../src/Infrastructure/Collections/SepaBatchCandidates.cs#L40) admet la quota. La [imputació](../src/Infrastructure/Finance/CollectionRepository.cs#L23) exigeix A quan el rebut té compte assignat. La [vinculació SEPA](../src/Infrastructure/Collections/SepaBatchRepository.Orders.cs#L33) exigeix B, congelat al lot. L’XML supera els dos esquemes malgrat la incompatibilitat.

**Criteri de correcció.** Comparar els identificadors de compte a la previsualització, al desament i a la generació. Explicar el bloqueig per línia. Provar A/A, A/B i rebut sense compte. Revisar els fitxers ja generats abans de permetre’n l’ús. Preservar l’original i l’historial. Acordar com regularitzar les quotes antigues sense reassignar-les automàticament.

**Estat: corregit.**
- **Previsualització.** Una quota amb compte assignat diferent del compte del perfil creditor vigent queda bloquejada amb el motiu `account` («Emès per a un altre compte»). Els rebuts sense compte, com les derrames, continuen disponibles.
- **Desament.** El desament torna a llegir les candidates dins la transacció. Si inclou una quota bloquejada, retorna 409 i no crea res.
- **Generació.** El detall del lot compara cada línia amb el compte del perfil congelat al lot. Una discrepància marca la línia com a `Changed` amb `Issue = "account"`. Per tant, `Valid()` impedeix generar i descarregar, fins i tot en lots desats abans d’aquesta regla. El fitxer ja generat, el hash i l’historial es conserven.
- **Prova.** `SepaBatchSaveTests.QuotasIssuedForAnotherAccountAreBlockedPerLineWhileAssessmentsWithoutAccountStayReady` cobreix A/A, A/B, la derrama sense compte, el desament rebutjat i un lot antic marcat. Si es treu la regla, la prova falla.
- **Regularització (decidida el 18/12/2026).** Manual, explícita i auditada, sense cap migració automàtica. A Rebuts emesos → «Regularitza comptes», l’administrador veu les quotes pendents amb un compte diferent del creditor SEPA vigent. Per a cadascuna tria el compte nou de la comunitat, escriu el motiu i confirma la revisió. El canvi s’afegeix a `ordinary_receipt_accounts` amb versió, actor i instant. El compte original es conserva a `original_issued_receipts` i l’historial es pot consultar. Es bloqueja si la quota és reservada en un lot SEPA no alliberat (`receipt.account.batch`), si té cobraments vigents (`receipt.account.paid`), si és anul·lada o en un exercici tancat. Un activador de PostgreSQL repeteix aquestes regles i impedeix modificar o esborrar l’historial. Proves a `ReceiptAccountTests`.

## A2 · Alta · Una cancel·lació obsoleta pot tornar a habilitar el cobrament

1. Obre una ordre pendent, versió 0, amb el lot a `Uploaded` (versió 4). Prepara una cancel·lació amb confirmació manual, referència de justificant i motiu.
2. Registra la presentació del lot en una altra operació (`Submitted`, versió 5).
3. Envia la cancel·lació anterior. S’accepta, s’allibera la reserva i el rebut torna a aparèixer disponible. Hi ha risc de doble cobrament si es torna a presentar mentre la primera ordre continua vigent.

La [UI](../frontend/src/app/sepa-order.ts#L110) i el [repositori](../src/Infrastructure/Collections/SepaBatchRepository.Orders.cs#L52) controlen la versió de l’ordre. Un canvi bancari del lot pot deixar-la intacta.

**Criteri de correcció.** Enviar també la versió del lot que l’administrador revisava. Contrastar totes dues versions dins la transacció després del bloqueig. Una acció obsoleta ha de donar 409 sense crear esdeveniments ni alliberar reserves. Recarregar i exigir una nova revisió del justificant definitiu. Cobrir cancel·lació, rebuig i reintent idèntic d’una operació ja aplicada.

**Estat: corregit.**
- `SepaOrderInput.BatchVersion` és obligatori: el valor 0 retorna 400.
- El repositori el compara amb la versió del lot després del bloqueig comunitari. Si no coincideix, retorna 409 sense crear cap esdeveniment ni alliberar cap reserva.
- Un reintent idèntic d’una operació ja aplicada continua tornant el detall.
- L’Angular envia la versió del detail que es revisava. Davant d’un 409, recarrega el detall i tanca el formulari.
- Prova: `SepaBatchSaveTests.BankRequiresApprovals` i `BankConfirmsImmediately`. Una cancel·lació i un rebuig preparats abans de registrar la presentació donen 409. Si es treu la comprovació, totes dues proves fallen.

## Altres observacions de gravetat mitjana per revisió de codi

- **M1 · Identificació de moviments.** El [selector](../frontend/src/app/sepa-order.html#L47) mostra data, import de l’abonament i vuit caràcters d’un identificador intern. Provar dos abonaments iguals el mateix dia i un d’agrupat. Mostrar una referència bancària recognoscible i l’import imputat. Afegir autor i moment a l’historial visible per a usuaris autoritzats.
  **Estat: corregit.**
  - Cada opció del selector mostra la data, l’import imputat a l’ordre i l’import total de l’abonament («imputat X de Y»). També mostra la referència bancària, o la descripció si no n’hi ha, retallada a 60 caràcters, i el número de fila de l’extracte. Ja no mostra l’identificador intern.
  - L’historial de l’ordre mostra qui l’ha registrat i quan, en l’hora local de la comunitat. Si la persona no es pot resoldre, mostra «Administrador».
  - Proves:
    - Backend (`BankConfirmsImmediately` i `BankRequiresApprovals`): un abonament agrupat retorna la fila, la referència i l’import imputat de cada ordre, i l’historial porta el nom de l’autor.
    - Frontend: dos abonaments iguals el mateix dia tenen opcions diferents, un abonament agrupat mostra l’import imputat, i es mostra l’autor o el text per defecte.
- **M2 · Imports.** El [generador](../src/Infrastructure/Collections/SepaCoreFileGenerator.cs#L15) limita cada ordre a 999.999.999,99 €. [La prova de totals](../tests/Api.Tests/SepaBatchSaveTests.cs#L363) exercita imports molt superiors en preparar el lot. Validar el límit abans de reservar, amb missatge per rebut. Provar el màxim i un cèntim més. Conservar la cobertura aritmètica.
  **Estat: corregit.**
  - La previsualització bloqueja amb el motiu `amount` («Supera l’import màxim SEPA») tot rebut amb saldo superior a `SepaCoreFileGenerator.MaximumDebit`.
  - El desament ho torna a comprovar i retorna 409 sense reservar res.
  - El detall d’un lot desat abans d’aquesta regla marca la línia com a canviada, de manera que no es pot generar ni descarregar.
  - Prova: `OrdersAreLimitedToTheSepaMaximumWhileTotalsStayExactBeyondTheDecimalRange`. Cobreix 1.000 rebuts al màxim, desats amb el total exacte, i un rebut d’un cèntim més, bloquejat i rebutjat en desar. També manté la cobertura aritmètica més enllà del rang de `decimal`: les 1.000 línies antigues d’un lot sumen aproximadament 1e29 amb el total exacte al detall i al llistat.
  - Si es treu la regla, la prova falla.
- **M3 · Disponibilitat de la clau.** Una [clau absent o mal formada](../src/Infrastructure/Collections/SepaIbanProtection.cs#L114) pot produir InvalidOperationException. El [tractament de desxifratge](../src/Infrastructure/Collections/SepaFileRepository.cs#L116) captura CryptographicException. Provar tots dos errors de configuració per HTTP i garantir un error controlat, sense secrets ni canvis d’estat. Distingir-los d’una clau vàlida però incorrecta.
  **Estat: corregit.**
  - Una clau absent o mal formada llança `SepaKeyUnavailableException`. `SepaKeyExceptionHandler` la converteix en un 503 ProblemDetails amb el codi `sepa.key.unavailable`. La resposta no inclou detalls de configuració ni de l’excepció. El registre només indica el nom del paràmetre.
  - Una clau vàlida però incorrecta continua donant 409.
  - L’Angular mostra que el xifratge del servidor no està configurat i que no s’ha desat cap canvi.
  - Prova: `MissingOrMalformedSepaKeysFailOverHttpWithoutChangingState`. Cobreix la generació i la descàrrega amb una clau buida, una clau que no és base64 i una clau de 16 bytes, que donen 503, i una altra clau vàlida, que dona 409. En tots els casos, els comptadors de lots, esdeveniments, línies, alliberaments i fitxers no canvien.
  - Si no es registra el gestor, la prova falla perquè retorna 500.

## Evidència i límits

- 47 proves d’API superades amb PostgreSQL 17 (filtre Sepa, Return o Collection), cap omesa. Inclouen revocació de permisos en desar o cancel·lar esborranys i devolució posterior al tancament. 43 proves Angular superades en quatre fitxers SEPA.
- Prova diagnòstica temporal sobre una còpia del commit amb clau efímera. Reprodueix A1 i A2 al nivell de repositori amb operacions successives. No s’ha simulat un segon càrrec. En corregir-los, convertir els dos casos en proves permanents amb el resultat segur esperat.
- XML de dues ordres per 210,00 € amb SHA-256 verificat. Validació correcta amb els XSD ISO pain.008.001.08 i EPC CORE. Cap enviament a portals bancaris.
- La descàrrega des d’una altra comunitat retorna NotFound. Còpia de l’esquema amb `pg_dump -Fc` i restauració amb `pg_restore --exit-on-error` en una altra base. El primer intent va fallar perquè la còpia parcial no incloïa l’extensió `btree_gist`. Instal·lada l’extensió abans de restaurar, la clau equivocada retorna conflicte i la clau recuperada per separat permet descarregar exactament els bytes originals.
- Resta provar la recuperació completa en un entorn independent amb el mecanisme definitiu de custòdia de claus, la revocació concurrent de permisos en modificar perfils i mandats, i la identificació de moviments ambigus des de la UI. La custòdia privada dels justificants encara s’ha de dissenyar.
