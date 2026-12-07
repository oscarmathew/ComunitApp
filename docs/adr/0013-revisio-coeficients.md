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

Finques → Revisa coeficients mostra el resum i una taula ZardUI en totes les
amplades, amb cerca, filtre de pendents, ordenació remota, densitat i paginació
amb lookahead. Les consultes són limitades; no es carreguen totes les files
al navegador per sumar-les. El resum no es redueix en filtrar o paginar.
Configura obre el formulari existent d'una finca en una vista separada; tornar
a la revisió recarrega els totals. Un canvi de comunitat descarta respostes antigues.

## Verificació

Proves de criteris exactes (99.999999, 100, 100.000001), zero i valors pendents,
model implícit, conjunt buit i pesos grans. PostgreSQL cobreix aïllament,
revocació, paginació, filtres independents del resum, canvi de model i suma
exacta de vuit pesos màxims. HTTP comprova membres/globals, comunitats alienes
i columnes de sort no permeses. Angular cobreix files, filtres, errors i context.
