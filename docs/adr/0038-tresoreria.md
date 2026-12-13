# ADR 0038 · Tresoreria per compte

## Context

Els extractes actuals contenen moviments i un instant de càrrega. La data
de l’última operació no acredita fins quan el banc ha informat del compte.
Una importació antiga o solapada pot arribar més tard que una de recent.

## Decisió

L’administració de la comunitat consulta per compte el moviment net conciliat
en EUR fins al dia civil actual de la comunitat. Es mostra per separat
l’instant de l’última importació en hora local i la data d’operació més
recent de les files vàlides no ignorades fins avui. Un compte sense extractes
es presenta explícitament com a tal.

El net suma els cobraments conciliats i resta els pagaments conciliats i
les devolucions vigents. Cada fila aporta només l’import assignat, encara
que la conciliació sigui parcial o agrupada. Una devolució conserva
l’ingrés original i resta una vegada el càrrec de retorn. Una comissió
només afecta el net quan se’n concilia el pagament. Desfer una assignació
o anul·lar una devolució actualitza la consulta. Importar, crear una factura,
vincular-la o emetre un rebut no modifica per si sol el net.

Els pendents inclouen les files vàlides sense conciliació completa fins
avui. Les files amb errors es mostren a part. Les files ignorades queden
fora dels dos recomptes. Els permisos i la comunitat es comproven al servidor
i les consultes vinculen cada moviment amb el compte del seu lot.

## Saldo de tancament

L’administrador confirma la data i el saldo final de cada compte en EUR,
amb signe i fins a dos decimals. Un zero confirmat és diferent de l’absència
de saldo. La data no pot ser futura a la zona de la comunitat ni anterior
a la darrera confirmada. Es pot corregir el mateix dia amb una nova revisió.
Cada canvi conserva autor i instant UTC. La transacció serialitza les
confirmacions, valida la revisió esperada i admet reintents idèntics.

Amb tancament, el net inclou només les operacions amb data posterior
al dia confirmat. Sense tancament, mostra tot l’historial conciliat fins
avui. Els recomptes de pendents i errors continuen incloent l’historial
anterior per no amagar feina pendent. No se suma el net al saldo confirmat.
Les importacions, incloses les antigues i solapades, no alteren el saldo
ni la data de cobertura. Els futurs recordatoris de la fase 4 podran
consultar aquesta data independentment de l’instant de càrrega.
