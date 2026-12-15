# ADR 0029 · Simulació de quotes ordinàries mensuals

La simulació és una consulta d’administració que parteix d’una versió aprovada del pressupost vigent a la data de venciment. Cada partida positiva té una regla de repartiment general o vinculada a la seva categoria. El servidor reutilitza les regles de parts iguals i coeficients, amb les finques i exclusions que corresponen a cada regla.

L’exercici té dotze períodes mensuals a partir de la seva data d’inici. Es reparteix l’import anual ordinari i l’import anual de reserva per separat en cèntims exactes. Els primers períodes absorbeixen els cèntims indivisibles. Per a cada període, els imports es reparteixen entre finques sobre els imports anuals encara pendents, d’acord amb el criteri de residus majors de l’ADR 0025. El fons de reserva anual es calcula sobre la despesa prevista amb l’arrodoniment de l’ADR 0026 i es distribueix proporcionalment a la quota ordinària anual de cada finca. El percentatge que es mostra a la quota és l’import de reserva dividit pel total del venciment.

Cal seleccionar un compte EUR de cobrament de la comunitat i, si el pressupost defineix un fons de reserva, un segon compte EUR diferent. El rebut previst inclou els dos imports en un únic total. Les seleccions i els imports d’aquesta primera versió són de previsualització. La consolidació dels rebuts haurà de conservar el repartiment i el pagador, i tenir en compte els imports ja consolidats si l’assemblea revisa el pressupost durant l’exercici.

## Configuració reutilitzable

Després de simular, l’administrador pot desar explícitament els comptes i la regla de cada partida positiva per comunitat, exercici i versió aprovada. El servidor torna a validar la simulació. La data només serveix per comprovar la vigència durant aquesta operació. No es desen venciments, imports ni pagadors. Cada mes es recalcula amb les dades vigents. Les regles es referencien per identificador i es comproven de nou en cada simulació. Una versió nova del pressupost no hereta automàticament la configuració anterior.

Cada canvi afegeix una revisió immutable amb actor i instant UTC. Les claus compostes impedeixen referències a altres comunitats. L’escriptura serialitza els canvis amb el mateix bloqueig que l’aprovació de pressupostos, comprova la revisió esperada i conserva les regles i els comptes en una única transacció. Les dades obsoletes retornen HTTP 409. Repetir les mateixes seleccions amb la revisió actual no genera historial redundant.

## Consolidació mensual i revisions

A Economia → Quotes, l’administrador revisa els imports i els pagadors sobre la configuració desada. Es reutilitza el criteri de titularitats de l’ADR 0027. En un relleu simple es tria un únic pagador per finca. Una finca amb import positiu i titularitat ambigua o absent s’ha de revisar abans de confirmar el venciment. Les files de zero euros es conserven sense pagador.

La confirmació torna a llegir i calcular la proposta dins d’una transacció serialitzable. Verifica una empremta de la proposta revisada i desa l’exercici, la versió aprovada, la revisió de la configuració, la data, l’actor i una instantània dels imports, els noms i la titularitat seleccionada. PostgreSQL impedeix duplicats per període fiscal i per mes civil de la comunitat. Una repetició idèntica recupera l’identificador consolidat. L’històric és immutable.

Quan els venciments consolidats difereixen del càlcul amb el pressupost i les regles actuals, es resten els seus imports del total anual per finca i component. El saldo ordinari i el de reserva es reparteixen entre els períodes pendents d’acord amb el mateix criteri de cèntims. Si la revisió puja de 100 a 120 euros de juliol a desembre després de sis quotes de 100 euros, el nou import anual per a la finca és de 1.320 euros. Els períodes anteriors a la vigència de la revisió que estiguin pendents s’han de completar amb el pressupost aplicable abans de recalcular el saldo. Si hi ha un excés consolidat en algun component, cal una rectificació explícita. L’edició de quotes mensuals com a import fix amb vigència i les rectificacions queden pendents.

## Emissió de rebuts ordinaris

L’administrador confirma l’emissió des del detall del venciment consolidat.
Una transacció emet un rebut per finca amb import positiu. El rebut té un
identificador propi i registra l’actor i l’instant UTC. La clau composta
el vincula a la fila immutable que conté el pagador, l’import ordinari i la
reserva. Les reiteracions recuperen els rebuts emesos i la base de dades
impedeix duplicats o rebuts d’import zero. El seguiment del cobrament,
les rectificacions i la remesa són operacions posteriors. L’[ADR 0046](0046-rectificacio-rebuts-ordinaris.md) regula el canvi de pagador, l’anul·lació i la reemissió sense alterar la quota consolidada.

## Simulació orientativa durant la preparació del pressupost

El resum de l’assistent i l’informe d’assemblea admeten una consulta opcional
amb la data d’inici, les partides positives, la reserva i les regles triades.
Es calcula el primer període pendent de l’exercici amb les regles vigents en
el moment de la consulta. Es reutilitza el càlcul de quotes ordinàries en
una lectura consistent de la comunitat, inclosos els ajustos per consolidacions
prèvies i el bloqueig si hi ha un excés consolidat. Si tots els períodes
estan consolidats, no es presenta una nova quota.

Es compara cada finca participant per identificador amb l’últim venciment
consolidat anterior a l’inici del període simulat, encara que sigui d’un altre
exercici. Una referència absent queda sense variació. Els imports mostrats
corresponen a un sol període i poden variar per l’arrodoniment mensual.

La consulta exigeix administració de la comunitat. No requereix comptes
bancaris ni retorna dades de titulars. No desa cap regla, aprova pressupostos
ni genera venciments o rebuts. Les condicions per consolidar continuen
sent les de la versió aprovada i la configuració de Quotes.
