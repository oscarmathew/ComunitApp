# ADR 0033 · Cobraments parcials i agrupats

## Context

Una transferència pot incloure quotes i derrames de diverses finques. Un
rebut també es pot liquidar amb més d’un ingrés. La coincidència exacta de
l’ADR 0032 passa a ser una preferència d’ordre en la cerca de rebuts pendents.

## Decisió

Cada confirmació manual aplica imports positius en EUR d’un únic ingrés
vàlid a un conjunt de rebuts emesos de la comunitat. La pantalla proposa
el menor dels dos saldos en afegir cada rebut. Es pot modificar abans de
confirmar. Una coincidència amb un altre moviment requereix revisar i
confirmar explícitament que són ingressos diferents.

El servidor recupera l’import de l’extracte, comprova compte, finca, tipus,
versió i saldo de cada rebut i rebutja el grup complet si alguna línia falla.
S’admeten fins a 500 rebuts diferents per operació. El saldo sobrant es pot
assignar en altres operacions. Imports decimals amb un màxim de dos decimals,
sense arrodonir, i cèntims enters a la interfície.

Les escriptures se serialitzen amb el bloqueig financer de comunitat dins
una transacció. La revisió de l’ingrés compta assignacions i anul·lacions.
La clau de petició i la petjada de la confirmació permeten repetir una
petició sense duplicar-la. Una confirmació nova exigeix saldos actualitzats.

Cada assignació identifica la fila bancària, el rebut i la versió de la
derrama si escau, amb claus foranes compostes per comunitat. Es conserva
l’actor i l’instant de cada operació. Una anul·lació amb motiu només afecta
l’assignació seleccionada i es registra una sola vegada. Els saldos es
calculen amb les assignacions vigents. No es pot ignorar una fila amb
assignacions actives ni rectificar el pagador d’una derrama cobrada en part
o del tot sense desfer primer els vincles.

## Conseqüències

La conciliació d’un ingrés i el cobrament d’un rebut tenen estats
independents. Assignar els 40 € d’una transferència a una quota de 100 €
concilia l’ingrés i deixa 60 € pendents al rebut. L’anul·lació corregeix
la vinculació interna. Les devolucions bancàries, les comissions, les
transferències al compte de reserva i els fitxers SEPA segueixen fluxos
separats. No es genera cap instrucció per al banc.
