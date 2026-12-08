# ADR 0012 · Valors de coeficient per finca

Estat acceptat. 6 de desembre de 2026.

## Regles confirmades

Valors amb un màxim de sis decimals, sense arrodoniment silenciós. El zero
és explícit i és diferent de pendent d'informar. Percentage admet 0..100;
RelativeWeight admet valors no negatius. La persistència és numeric(28,6),
amb límit tècnic 9999999999999999999999.999999. L'API rep i retorna text decimal
invariant, sense notació científica, signe o separadors de milers. La UI admet
coma o punt com a separador decimal i normalitza a punt, sense convertir a
Number. Domini/Application utilitzen decimal, mai float/double.

El servidor rebutja l'entrada amb més de sis decimals, fins i tot si els
sobrants són zeros. Rebutja valors fora de rang i canvis de valor idèntic per
al mateix model. No es verifica que el total de comunitat sigui 100 en cada
edició individual: cal permetre completar les finques progressivament. Abans
d'habilitar repartiments, caldrà validar tots els participants, valors pendents,
total percentual 100 o suma positiva de pesos, i les regles de despesa.
Els càlculs i arrodoniment monetari continuen pendents.

## Revisions i canvi de model

PropertyCoefficientRevision conserva CommunityId/PropertyId, ID, revisió de
model, versió consecutiva per finca, valor decimal, motiu, actor i instant UTC.
La vigència és immediata, sense programació ni retroactivitat en aquest increment.
No s'editen ni eliminen revisions; motiu i identitat provenen del flux autoritzat.
Les FK compostes impedeixen vincular una finca o model d'una altra comunitat.
Rollback bloquejat si hi ha valors registrats. No hi ha eliminació d'historial.

Cal confirmar explícitament el model (ADR 0011) abans d'informar valors. Cada
valor queda lligat a aquella revisió. Canviar de model deixa els valors actuals
pendents per al nou model; no converteix percentatges en pesos ni recupera
valors antics si es torna a seleccionar un model anterior. L'historial conserva
el model i la seva versió per interpretar cada valor. La versió de finca es
manté consecutiva entre models.

## Autorització, concurrència i capes

Només administradors locals: també per consulta/historial. L'API utilitza CSRF.
El servei consumeix ports de coeficients/model, identitat i TimeProvider;
valida abans de construir el domini. El repositori torna a comprovar finca,
comunitat, administració, revisió de model i versió en INSERT SELECT.
Índex únic CommunityId/PropertyId/Version, instants no decreixents.

Els canvis de model i de valors obtenen un lock de la comunitat dins de la
transacció abans de la inserció. Això serialitza aquestes operacions i evita
que un canvi de model intercalat accepti una escriptura amb model obsolet.
El client envia les versions de valor i model; un conflicte retorna 409 i
manté el formulari perquè l'usuari pugui revisar i recarregar.

La UI ZardUI centralitza la configuració a la gestió comunitària (ADR 0013),
separa consulta, configuració i historial, i usa la zona de comunitat
amb fallback UTC. No genera obligacions econòmiques. Futures consolidacions
conservaran snapshots de model, revisió, valors, titularitat i regles aplicades.
