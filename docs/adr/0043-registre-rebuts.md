# ADR 0043 — Registre de rebuts emesos

Decisió acceptada per a la fase 2. Complementa els ADR 0029, 0033 i 0035.

## Abast i accés

Economia → Rebuts reuneix les quotes ordinàries i les derrames emeses.
La consulta, l’historial de cobraments i el CSV requereixen administració
de la comunitat al servidor. Les respostes HTTP no admeten memòria cau.
La clau d’un rebut inclou comunitat, tipus, finca i identificador. La
consulta no emet rebuts, modifica cobraments ni crea remeses.

## Saldos

El registre i Impagats comparteixen la consulta de `receipt_balances`. Es
considera la versió vigent de cada rebut. El filtre de dates és inclusiu i
correspon al venciment. Els saldos són els actuals, fins i tot si es filtra
un període passat. El total i la pàgina es llegeixen en una mateixa
transacció PostgreSQL amb aïllament Repeatable Read.

- El cobrat és l’import emès menys el saldo pendent. Els cobraments anul·lats
  i les devolucions vigents deixen de reduir el pendent.
- «Amb pendent» inclou qualsevol saldo positiu. «Parcial» exigeix un saldo
  positiu inferior a l’import emès.
- «Vençut» exigeix saldo positiu i venciment anterior a la data civil local.
  «Retornat» exigeix saldo positiu i una devolució vigent. Els indicadors
  mostren el saldo pendent de cada subconjunt i es poden solapar.
- Les sumes es fan amb numeric a PostgreSQL. Els imports es transmeten com
  a text decimal en EUR. El percentatge gràfic es calcula en cèntims i
  només arriba al 100 % quan el saldo és zero.

## Historial i exportació

L’historial consulta els cobraments, devolucions i anul·lacions del rebut
en obrir el detall. Mostra la data del moviment bancari i l’instant de
registre de l’operació. El CSV torna a consultar totes les files del filtre
aplicat, en el mateix ordre i amb un màxim de 5.000. Es protegeixen els
camps de text davant fórmules i es rebutgen les exportacions incompletes.
