# ADR 0036 · Pagaments de despeses amb càrrecs d’extracte

## Context

Una factura de 100 € es pot pagar en dos terminis. Un càrrec de 150 €
pot liquidar aquella factura i 50 € d’una altra. Crear o vincular una
despesa a partir de l’extracte només en documenta l’origen.

## Decisió

L’administrador de la comunitat confirma explícitament les assignacions.
Pot repartir un càrrec pendent entre despeses de la mateixa comunitat.
Si la fila ja té un vincle documental, només admet aquella despesa.
S’exclouen ingressos, files amb errors, files ignorades i devolucions vigents.
Una coincidència bancària exigeix una confirmació addicional.

Cada import és positiu en EUR amb un màxim de dos decimals. La suma no pot
superar el disponible del càrrec i cada línia respecta el pendent de la
despesa. Una confirmació admet fins a 500 despeses diferents. Dins la
transacció es comproven els permisos, la revisió del càrrec i els pendents
després d’obtenir el bloqueig de la comunitat. Un conflicte invalida tot
el repartiment. Repetir la mateixa petició amb la mateixa clau no el duplica.

Cada assignació es pot desfer individualment amb motiu. Els registres
conserven autor i instant i són immutables. Els saldos es calculen amb les
assignacions vigents. Mentre en quedi alguna, la fila no es pot ignorar,
convertir en devolució ni utilitzar per donar d’alta una altra despesa.

## Conseqüències

El resum d’assemblea continua comptant les despeses per data de registre
econòmic, independentment de quan es paguin. Les despeses anteriors es
mostren pendents fins que se’n conciliï el pagament. Aquesta operació
no ordena transferències ni calcula el saldo del compte bancari.

## Consulta des de la despesa

La fitxa separa els moviments vinculats documentalment dels càrrecs assignats
a pagaments. Cada accés obre la fila concreta de l’extracte del mateix compte
i comunitat. Els pagaments desfets conserven l’enllaç per consultar l’historial.
Obrir una fila no canvia el saldo ni la conciliació.
