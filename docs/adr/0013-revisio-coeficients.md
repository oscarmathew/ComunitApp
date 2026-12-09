# ADR 0013 · Revisió conjunta dels coeficients

Estat acceptat. 7 de desembre de 2026.

## Abast i regles

La consulta revisa totes les finques actuals de la comunitat per a la revisió
vigent del model. No desa una aprovació, no congela valors, no genera obligacions
ni autoritza repartiments. L'historial continua definit als ADR 0011/0012.

Ordre dels estats: ModelRequired si el model és implícit (versió 0);
NoProperties si no hi ha finques; MissingValues si alguna no té valor per
al model vigent; PercentageTotalInvalid si el total no és exactament 100;
WeightTotalInvalid si el total de pesos és zero; Valid en la resta de casos.
El zero explícit compta com a informat. No s'utilitza tolerància ni arrodoniment.
Canviar de revisió de model deixa pendents els valors que no s'hi han informat.

Valid indica només completesa i total coherent per al conjunt de comunitat.
Els futurs repartiments hauran de validar, dins la seva operació transaccional,
la configuració, els valors, els participants elegibles i les regles de despesa,
amb la instantània corresponent. No es pot reutilitzar l'estat d'aquesta pantalla
com a autorització per calcular o consolidar una obligació.

## Precisió i consistència

Cada valor persisteix com a numeric(28,6) i s'utilitza decimal en .NET. SUM
s'executa amb numeric de PostgreSQL i es materialitza com a text: sumar diversos
pesos màxims pot superar la precisió decimal disponible de CLR, fins i tot
sense superar el seu rang. El domini avalua el total en unitats enteres d'una
milionèsima amb BigInteger, i retorna text decimal canònic. No hi ha Number,
float/double ni arrodoniment d'un total. Això no altera el format dels valors.

El lector utilitza una transacció RepeatableRead per llegir autorització,
model, totals i pàgina de finques de la mateixa instantània. Les consultes
inclouen CommunityId i administració local. No bloquegen els canvis ni deixen
una validació persistent. L'usuari pot actualitzar la lectura explícitament.

## Capa de lectura i UI

ICoefficientReviewReader és un port de només lectura d'Application. El lector
d'Infrastructure projecta només els camps necessaris i calcula totals globals
abans dels filtres de la llista. CoefficientReviewService, derivat de BaseLogic,
valida permisos i PageQuery i delega el criteri al domini. El controlador
adapta GET /api/communities/{communityId}/coefficient-review. No cal CSRF per GET.
No es concedeix accés a membres o administradors globals sense rol local.

Configuració de la comunitat → Gestió de coeficients mostra el resum i una taula ZardUI en totes les
amplades, amb cerca, filtre de pendents, ordenació remota, densitat i paginació
amb lookahead. Les consultes són limitades; no es carreguen totes les files
al navegador per sumar-les. El resum no es redueix en filtrar o paginar.
Configura obre el formulari del valor seleccionat dins de la gestió comunitària; tornar
a la revisió recarrega els totals. Un canvi de comunitat descarta respostes antigues.

## Verificació

Proves de criteris exactes (99.999999, 100, 100.000001), zero i valors pendents,
model implícit, conjunt buit i pesos grans. PostgreSQL cobreix aïllament,
revocació, paginació, filtres independents del resum, canvi de model i suma
exacta de vuit pesos màxims. HTTP comprova membres/globals, comunitats alienes
i columnes de sort no permeses. Angular cobreix files, filtres, errors i context.

## Punt únic de configuració

Decisió de l'usuari confirmada el 8 de desembre de 2026: els coeficients es
configuren exclusivament des de la gestió de coeficients de la comunitat.
La taula de Finques només té una acció Visualitza. La fitxa de finca mostra
el coeficient en consulta, amb el model i sense cap formulari o acció per
modificar-lo. L'edició de dades generals i la gestió de titularitats són accions
separades dins de la fitxa. Els endpoints per finca continuen sent el contracte
API del valor individual; això no crea un segon punt d'edició a la UI.

El model continua a Configuració → Model de coeficients (ADR 0011). La gestió
conjunta agrupa resum, valors i accés als formularis/historials corresponents.
Les URLs antigues d'edició de coeficient sota Finques es normalitzen a consulta.
La fitxa només consumeix dades existents: propietat, coeficient i titularitats
amb paginació limitada i avís de continuació. Incidències i estat de pagaments
s'incorporaran quan els seus mòduls estiguin implementats; no s'inventa cap estat.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
