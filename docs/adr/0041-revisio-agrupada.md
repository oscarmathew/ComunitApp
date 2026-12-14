# ADR 0041 — Revisió agrupada d’extractes

Acceptada. Complementa els ADR 0017 i 0036.

## Propostes i selecció

El compte delimita la consulta. Cada pàgina conté fins a 500 moviments vàlids
pendents, de qualsevol extracte del compte, sense conciliacions actives.
S’agrupen per emissor, concepte, signe i proposta. Les anotacions opcionals
de `statement_review_hints` es vinculen a una fila concreta de la comunitat.
Són orientatives i no modifiquen l’extracte ni ensenyen regles globals.
Si existeix una regla desada o un historial unívoc, la fitxa del primer
càrrec seleccionable aporta la categoria suggerida per al grup.

Cada administrador tria explícitament els càrrecs i la categoria. Crear una
categoria és una operació independent. La selecció inicial és buida.
Els abonaments, els possibles impagats identificats i els candidats amb
coincidències es deriven a la revisió individual. La coincidència d’import
amb una despesa vigent també necessita revisió individual. Dos càrrecs
recurrents en dates diferents es poden confirmar junts si tots dos superen
les comprovacions prèvies.

## Confirmació

L’API autoritza l’administrador i torna a calcular els candidats dins del
bloqueig transaccional de comunitat compartit amb la conciliació. Accepta
fins a 100 identificadors diferents i les versions corresponents. Només
admet un mateix grup i una categoria de la comunitat. Els imports i les
dates provenen de les files originals. La UI suma cèntims amb BigInt.

Una única transacció crea una despesa per càrrec, registra la decisió de cada
fila i conserva la selecció, l’actor, la categoria, l’instant i la clau de
reintent. Qualsevol conflicte desfà tota l’operació. Repetir la mateixa
petició amb la mateixa clau retorna el recompte inicial. Canviar la selecció,
l’autor, el compte o la categoria amb la mateixa clau dona conflicte.
Els pagaments, devolucions i saldos mantenen els seus circuits de confirmació.
