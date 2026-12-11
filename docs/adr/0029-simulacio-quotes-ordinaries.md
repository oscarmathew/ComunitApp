# ADR 0029 · Simulació de quotes ordinàries mensuals

La simulació és una consulta d’administració que parteix d’una versió aprovada del pressupost vigent a la data de venciment. Cada partida positiva té una regla de repartiment general o vinculada a la seva categoria. El servidor reutilitza les regles de parts iguals i coeficients, amb les finques i exclusions que corresponen a cada regla.

L’exercici té dotze períodes mensuals a partir de la seva data d’inici. Es reparteix l’import anual ordinari i l’import anual de reserva per separat en cèntims exactes. Els primers períodes absorbeixen els cèntims indivisibles. Per a cada període, els imports es reparteixen entre finques sobre els imports anuals encara pendents, d’acord amb el criteri de residus majors de l’ADR 0025. El fons de reserva anual es calcula sobre la despesa prevista amb l’arrodoniment de l’ADR 0026 i es distribueix proporcionalment a la quota ordinària anual de cada finca. El percentatge que es mostra a la quota és l’import de reserva dividit pel total del venciment.

Cal seleccionar un compte EUR de cobrament de la comunitat i, si el pressupost defineix un fons de reserva, un segon compte EUR diferent. El rebut previst inclou els dos imports en un únic total. Les seleccions i els imports d’aquesta primera versió són de previsualització. La consolidació dels rebuts haurà de conservar el repartiment i el pagador, i tenir en compte els imports ja consolidats si l’assemblea revisa el pressupost durant l’exercici.

## Configuració reutilitzable

Després de simular, l’administrador pot desar explícitament els comptes i la regla de cada partida positiva per comunitat, exercici i versió aprovada. El servidor torna a validar la simulació. La data només serveix per comprovar la vigència durant aquesta operació. No es desen venciments, imports ni pagadors. Cada mes es recalcula amb les dades vigents. Les regles es referencien per identificador i es comproven de nou en cada simulació. Una versió nova del pressupost no hereta automàticament la configuració anterior.

Cada canvi afegeix una revisió immutable amb actor i instant UTC. Les claus compostes impedeixen referències a altres comunitats. L’escriptura serialitza els canvis amb el mateix bloqueig que l’aprovació de pressupostos, comprova la revisió esperada i conserva les regles i els comptes en una única transacció. Les dades obsoletes retornen HTTP 409. Repetir les mateixes seleccions amb la revisió actual no genera historial redundant.
