# ADR 0037 · Seguiment pressupostari

## Decisió

L’administrador tria un exercici i una data de tall dins de l’exercici.
Es compara la previsió anual de la versió aprovada de número més alt amb
data d’efecte igual o anterior al tall amb les despeses datades entre l’inici
i el tall, tots dos inclosos. Un esborrany pendent no substitueix l’aprovació.
El tall filtra dates econòmiques. Pot incloure despeses introduïdes després
amb data anterior o revisions amb efectes retroactius.

La despesa compta una vegada pel seu import íntegre. Els pagaments parcials
i les anul·lacions de conciliacions no canvien l’execució. El detall indica
el pendent de pagament actual. El marge és la diferència entre despesa
prevista i registrada. La reserva prevista es mostra per separat.

La comparativa uneix per identificador de categoria les partides de la
versió i els totals de l’informe complet, sense dependre de la paginació.
Es conserva el nom pressupostat. Es diferencia una previsió de zero d’una
categoria absent. En ambdós casos el percentatge no té denominador i la
despesa compta íntegrament al total. Els imports s’operen en cèntims sencers.

## Interpretació

La proporció de dies transcorreguts contextualitza l’execució. No es
pressuposa un ritme de despesa uniforme. Es destaca l’excés real sobre
el pressupost anual sense penalitzar una factura anual anticipada.
