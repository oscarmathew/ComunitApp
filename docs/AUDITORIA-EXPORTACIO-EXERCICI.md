# Revisió del ZIP anual · P1.2

**Versió auditada** · `54786e1`. Àmbit del dictamen limitat a la descàrrega anual. Recomanació de continuar amb dades fictícies i ajornar la distribució del ZIP a tercers fins a resoldre E1 i validar-ne el contingut amb el pilot i la gestoria.

## E1 · Alta per a la distribució externa · El text lliure pot identificar persones

[El generador](../src/Infrastructure/Finance/YearEndExportWriter.cs#L41) escriu el concepte, la referència i l’emissor a moviments.csv. [CreateExpense](../src/Domain/Banking/StatementImport.cs#L74) copia el concepte a la descripció de la despesa. Aquesta també apareix a despeses.csv i pot passar a un abonament de proveïdor. Els motius, l’acord i el nom de qui va tancar poden incloure altres dades personals. SafeText protegeix contra fórmules de full de càlcul. El contingut continua sent llegible.

**Encàrrec.** Proposar una exportació estàndard amb llista explícita de camps. Preservar identificadors interns, relacions, imports i dates. Revisar els textos de tots sis CSV, incloses despeses antigues sense origen. Reservar la variant detallada fins a validar finalitat, destinataris i permisos. No canviar l’extracte original. Provar amb marcadors diferents a cada camp i cercar-los dins de tots els CSV descomprimits. Corregir l’afirmació que el ZIP actual exclou qualsevol IBAN o pagador. No s’ha constatat accés de persones sense permís.

## E2 · Mitjana · La traça perd la identitat d’alguns enllaços

[La consulta](../src/Infrastructure/Finance/YearEndRepository.Export.cs#L60) fa servir c.id per incloure abonaments, però no el retorna. El detall de despeses identifica l’abonament amb c.id i la traça apunta a la factura c.expense. Si hi ha dos abonaments iguals sobre la mateixa factura, l’import no identifica quina línia correspon a cada moviment. Tampoc es conserva a la sortida la imputació concreta d’una devolució bancària.

**Encàrrec.** Incloure identificador de l’esdeveniment, de la línia afectada i de l’operació d’origen quan escaigui. Conservar les relacions entre exercicis encara que la factura original sigui fora del ZIP. Provar dos abonaments del mateix import i una devolució entre cobraments parcials. Cada enllaç ha de poder reconstruir-se per ID.

## E3 · Mitjana · Registre i anul·lació comparteixen una marca temporal

[AfterClosure](../src/Infrastructure/Finance/YearEndExportWriter.cs#L136) marca «Registrat després del tancament» si el registre **o** l’anul·lació són posteriors. La consulta també prioritza el motiu de l’anul·lació sobre l’original i retorna una sola fila. La guia promet que la traça només creix. La data bancària determina el període i és independent del moment de registre.

**Encàrrec.** Separar alta i anul·lació en esdeveniments vinculats amb moment i motiu propis. Provar els casos permesos pel domini. Un canvi posterior no hauria de reescriure una fila anterior. Distingir l’empremta de la revisió de qualsevol comprovació del ZIP complet.

## E4 · Mitjana · Les files amb error es poden confondre amb moviments vàlids

En exercicis oberts, [el recompte](../src/Infrastructure/Finance/YearEndRepository.cs#L103) separa files amb errors. [El detall](../src/Infrastructure/Finance/YearEndLedger.cs#L37) inclou tots els moviments datats no ignorats i moviments.csv no informa dels errors. Amb data i import llegibles però una altra incidència, sumar les files pot donar una interpretació incorrecta.

**Encàrrec.** Distingir files vàlides i amb error, indicar la regla de còmput i explicar per separat els errors sense data. Verificar que els recomptes per compte quadren amb el detall del provisional.

## E5 · Baixa · El nom de fitxer del navegador pot quedar desfasat

[Angular](../frontend/src/app/year-end-review.ts#L108) decideix el sufix provisional a partir de la revisió que tenia en pantalla. Si un segon administrador tanca mentrestant, l’API retorna un ZIP tancat però el navegador encara l’anomena provisional. Llegir el nom validat de Content-Disposition, conservar un nom alternatiu segur i provar dues sessions.

## Coherència documental

- El nom del compte es recupera de review.Accounts en tancar. Corregir les seccions anteriors de la [guia](EXPORTACIO-EXERCICI.md) que indiquen el contrari.
- La comunitat i el nom de qui va tancar es consulten en el moment de l’exportació. Un canvi de nom pot canviar resum.csv. L’empremta de revisió no cobreix tots els CSV.
- Distingir la reproducció de totals històrics de la identitat byte a byte amb totes les fonts inalterades.

## E6 · Baixa · El ZIP rebutja dates vàlides del domini

[BudgetTerms.ValidPeriod](../src/Domain/Budgets/BudgetTerms.cs#L8) accepta els anys naturals 1979 i 2108. En tots dos casos [LastWriteTime](../src/Infrastructure/Finance/YearEndExportWriter.cs#L93) provoca ArgumentOutOfRangeException. Limitar només la data tècnica de les entrades ZIP a 1980–2107, amb un valor alternatiu determinista fora de rang. Conservar les dates reals als CSV i provar també els dos anys límit.

## Comprovacions independents

Prova temporal en .NET 10 amb el generador compilat del commit i dades fictícies, fora del repositori.

- E1. Crear StatementImportRow amb import −10,00 i un marcador com a descripció. Passar la despesa de CreateExpense i el moviment amb el mateix marcador al generador. Descomprimir i comprovar que el marcador surt a moviments.csv i despeses.csv. La referència i l’emissor també apareixen al primer.
- E3. Simular una línia registrada el 31 de gener, tancament l’1 de febrer i anul·lació el 2. La mateixa fila canvia de «No» a «Sí». La prova comprova el comportament del generador amb una entrada sintètica. No demostra que l’API permeti anul·lar moviments d’un exercici bloquejat.
- E6. Confirmar ValidPeriod i executar Write amb cada data final. En tots dos casos falla l’assignació de la marca temporal.
- E2, E4 i E5 són observacions de revisió estàtica. Cal afegir els casos d’integració descrits.
- 18 proves superades amb PostgreSQL 17 (FinanceHttpTests i FinanceRepositoryTests), cap omesa. Inclouen permisos, revocació, totals històrics, reexportació, absències i capçaleres HTTP. Sis proves Angular de year-end-review superades. El simulador avisa que no implementa la navegació a un altre document. No s’ha verificat el nom desat en un navegador real.

## Resolució

Totes les incidències estan resoltes. El detall de camps i regles és a la [guia](EXPORTACIO-EXERCICI.md#5-increment-2--descàrrega-de-lexercici).

| Incidència | Estat | Correcció | Prova |
|---|---|---|---|
| E1 | Resolta | Modalitat estàndard amb llista explícita de camps. S’eliminen la descripció de despeses (també antigues i abonaments), els motius, l’acord i el nom de qui va tancar. Els moviments ja no portaven concepte, referència ni emissor. La guia ja no afirma que el ZIP exclou qualsevol dada personal: les etiquetes de configuració (comunitat, comptes, categories i finques) són el límit residual. | `YearEndExportTests.StandardExportOmitsEveryFreeTextFieldAndKeepsEachLinkAndErrorRowIdentifiable`: un marcador per camp, cercat a tots sis CSV descomprimits. |
| E2 | Resolta | `traca.csv` porta l’ID de l’esdeveniment, el destí i la línia afectada (l’abonament en el cas d’abonaments), si són al ZIP, i l’operació d’origen d’una devolució. | Mateixa prova: dos abonaments iguals i una devolució entre cobraments parcials. `FinanceRepositoryTests` comprova l’enllaç entre exercicis. |
| E3 | Resolta | Una fila «Registre» i una «Anul·lació» per esdeveniment, amb el mateix ID i el seu instant. «Registrat després del tancament» es calcula per fila. El resum explica l’abast de l’empremta. | `AnUndoAfterClosureAddsItsOwnRowAndLeavesTheRegistrationUnchanged` i la prova PostgreSQL. |
| E4 | Resolta | `moviments.csv` afegeix «Estat» i «Codis d’error». El resum explica la regla de còmput i els errors sense data. | La prova PostgreSQL quadra els recomptes de `comptes.csv` amb el detall provisional. |
| E5 | Resolta | Angular llegeix el nom de `Content-Disposition` i només accepta noms simples. Si no n’hi ha, usa el nom calculat a la pantalla. | `year-end-review.spec.ts`: dues sessions (pantalla oberta, servidor tancat), nom alternatiu i noms rebutjats. Pendent de verificar en un navegador real. |
| E6 | Resolta | La data interna de les entrades ZIP es limita a 1980-01-01..2107-12-31. Els CSV conserven les dates reals. | `ZipEntryTimesStayInRangeWhileTheCsvKeepsTheRealDates` (1979, 2108 i 2027). |
| Coherència documental | Resolta | La guia indica que el nom del compte surt de `review.Accounts` en tancar, que el nom de la comunitat és el vigent en exportar, l’abast de l’empremta i la diferència entre totals històrics i identitat byte a byte. | — |

La recomanació es manté: no distribuir el ZIP a tercers fins a validar-ne el contingut amb el pilot i la gestoria. La modalitat detallada continua pendent d’aquesta validació.
