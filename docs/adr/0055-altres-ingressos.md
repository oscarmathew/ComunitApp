# ADR 0055 · Altres ingressos sense rebut

Estat implementat. Tractament proposat al responsable i continuació autoritzada amb «Segueix».

## Tractament

L’administrador pot classificar manualment el disponible d’un ingrés bancari
vàlid com a altre ingrés. Requereix import positiu en EUR amb fins a dos
decimals, motiu, confirmació explícita, revisió de saldo i clau de petició.
Els possibles duplicats requereixen confirmació pròpia.

No es crea cap rebut ni cap despesa. Una entrada de 150 € amb 100 € imputats
a un rebut deixa 50 € disponibles. Si es classifiquen aquests 50 €, el
moviment queda completament conciliat, el registre de rebuts conserva els
100 € cobrats i l’exercici mostra 50 € d’altres ingressos.

Una anul·lació només allibera l’import de la classificació seleccionada.
Conserva motiu, autor, instant i registre original. Els reintents idèntics
retornen el mateix resultat. Un canvi de dades amb la mateixa clau es rebutja.

Els traspassos entre comptes i els abonaments de proveïdors mantenen el seu
tractament separat. Els tipus o categories específiques d’ingrés no s’han
introduït en aquest increment.

## Persistència i permisos

Les taules other_incomes i other_income_reversals són immutables, amb
relacions compostes de comunitat i origen. La classificació i la seva
anul·lació es serialitzen sota els bloqueigs d’accés i financer comunitari.
El disponible i la revisió inclouen cobraments, abonaments i altres ingressos.
Una petició obsoleta no consumeix saldo.

La data econòmica és la data del moviment bancari. Els triggers impedeixen
classificar o anul·lar dins d’un exercici tancat. Els intents d’eliminar
l’extracte també tenen en compte classificacions anul·lades per preservar
l’historial. Els permisos es comproven en lectures i escriptures, també en
reintents. No es concedeix accés a membres o comunitats alienes.

## API i interfície

Ruta base `api/communities/{community}/statements/{batch}/rows/{row}/other-incomes`.

- GET retorna disponible, revisió, possible duplicat i historial.
- POST registra una classificació confirmada.
- POST `{id}/reversals` registra una anul·lació amb motiu.
- Les escriptures requereixen CSRF. Les respostes no s’han de desar en memòria cau.

La revisió del moviment incorpora la pestanya Altres ingressos. Permet
classificar, revisar historial i anul·lar. Tresoreria conserva el net
conciliat i distingeix els altres ingressos inclosos. El saldo bancari
confirmat manualment conserva el seu valor i la seva data.

## Exercicis i exportació

YearEndTotals.OtherIncome i ledger.otherIncomes conserven el total i el detall
vigent al tancament segons la data bancària. El fingerprint cobreix també
aquest detall. Els tancaments anteriors no s’alteren i mostren «No disponible»
per al total nou. El detall buit d’una exportació antiga s’ha de llegir
juntament amb aquesta absència, sense deduir-hi un total zero.

El ZIP estàndard afegeix altres-ingressos.csv amb ID, moviment, data i import.
La traça separa registre i anul·lació amb les seves dates. No exporta el motiu
ni l’autor identificable. Les despeses i els rebuts mantenen els seus totals
independents.

## Continuïtat

Queden pendents transferències internes, el tractament dels seus càrrecs i les
devolucions parcials o agrupades. La sincronització bancària es proposa a
l’ADR 0054 i no és un prerequisit per revisar els extractes importats.
