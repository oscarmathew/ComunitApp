# ADR 0032 · Revisió d’ingressos d’extracte

## Context

Diverses finques poden pagar el mateix import. El concepte bancari pot ser
incomplet i un mateix moviment pot aparèixer en extractes solapats.

## Decisió

La revisió d’un ingrés pendent, positiu, datat i vàlid en EUR permet consultar
els rebuts emesos pel mateix import. El servidor obté l’import i el compte de
la fila i del seu lot, dins la comunitat administrada. La cerca paginada
per finca, pagador o referència s’aplica sobre aquests candidats.

La vista PostgreSQL `issued_receipts` projecta les dues fonts sense duplicar
les obligacions. A les quotes suma ordinària i reserva del detall consolidat
i consulta el compte de cobrament de la revisió vigent quan es va consolidar.
A les derrames, sense compte de cobrament específic, mostra l’última versió
del pagador de cada rebut i el nom actual de la finca.

La coincidència de compte, data, import, concepte i referència entre files
vàlides genera un avís de possible duplicat. L’avís no identifica de manera
inequívoca una operació bancària.

## Conseqüències

Consultar candidats manté la fila pendent i preserva els rebuts originals.
L’assentament del cobrament, la seva reversió i els criteris per a imports
parcials o agrupats requereixen una decisió diferenciada.
