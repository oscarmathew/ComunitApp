# ADR 0046 · Rectificació de rebuts ordinaris

## Decisió acceptada

L’administració de la comunitat pot corregir el pagador o anul·lar l’emissió d’un rebut ordinari. Si hi ha algun cobrament actiu, encara que sigui parcial, o una devolució vigent, ambdues accions queden bloquejades. El servidor comprova permisos i estat en cada operació.

- La quota consolidada conserva la finca, l’import ordinari, la reserva, el venciment i la titularitat original. El rebut té un únic pagador entre les titularitats admissibles del període segons les regles d’emissió. Corregir-lo exigeix seleccionar una altra titularitat.
- Anul·lar retira el rebut dels imports emesos i cobrables. El venciment continua visible a Economia → Quotes → Venciments consolidats. Repetir l’emissió mensual no el reactiva.
- Tornar a emetre exigeix triar explícitament el pagador i confirmar l’operació sobre el mateix identificador. Tots els canvis exigeixen un motiu i conserven autor, instant, pagador i versió.

## Persistència i concurrència

L’emissió inicial és la versió 1. Les revisions són immutables i tenen claus compostes per comunitat. El registre de rebuts, els saldos i la conciliació consulten la versió vigent. L’historial dels cobraments conserva el nom del pagador en el moment de l’assignació. Els cobraments anteriors a la migració utilitzen el nom de l’emissió original.

Cada escriptura comparteix el bloqueig financer de la comunitat i revalida la versió. Repetir la mateixa petició amb el mateix identificador retorna el resultat anterior. Reutilitzar-lo amb altres dades o cobrar una versió obsoleta genera un conflicte.

## Verificació

Les proves amb PostgreSQL cobreixen permisos, venda durant el mes, reintents, versions, anul·lació, reemissió i bloquejos per cobrament o devolució. Les proves Angular comproven la selecció, el motiu i els reintents. El recorregut en navegador inclou l’historial i la recuperació des de Quotes. Les remeses SEPA queden per a la fase 3.
