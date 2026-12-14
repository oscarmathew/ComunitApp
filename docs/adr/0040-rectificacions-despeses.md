# ADR 0040 — Rectificacions i anul·lacions de despeses

Acceptada. Complementa els ADR 0017 i 0036.

## Decisió

L’administrador amb accés a la comunitat pot rectificar o anul·lar una
despesa manual vigent sense pagaments actius ni vincles amb extractes.
La vista `correctable_expenses` aplica el mateix criteri a la fitxa i a
l’escriptura. El servidor el torna a comprovar dins la transacció, sota
el mateix bloqueig de comunitat que la conciliació.

Cada operació conserva l’original i registra el motiu obligatori, l’usuari,
l’instant i la clau de reintent a `expense_corrections`. Rectificar crea
una nova despesa manual en EUR en la mateixa transacció. Anul·lar requereix
una acció explícita i deixa buida la referència a la substituta. Les claus
compostes impedeixen enllaços entre comunitats i dues substitucions d’una
mateixa versió. PostgreSQL impedeix modificar o esborrar els canvis.

Un reintent idèntic retorna el mateix identificador. Si canvien el contingut,
l’autor o l’original, la mateixa clau dona conflicte. La fitxa permet recórrer
les versions en tots dos sentits. L’historial paginat inclou les anul·lacions.

## Efecte econòmic

El registre, els informes, les exportacions, el seguiment pressupostari, el
tauler i les opcions de conciliació parteixen de `current_expenses`. La data
civil de la versió vigent determina el període. Una rectificació que canvia
d’any també modifica els informes que es tornin a generar de l’any anterior.
La correcció per si sola no genera cap moviment bancari.

## Despeses amb pagaments o vincles bancaris

Si una despesa vigent té pagaments actius, encara que siguin parcials,
o prové d’un extracte o hi està vinculada, l’administrador pot rectificar
el concepte i la categoria amb motiu obligatori. L’acció `Classify` només
accepta aquests dos camps com a dades de classificació. Rebutja una
substitució, una categoria aliena a la comunitat o un canvi sense efecte.
La substitució i l’anul·lació continuen bloquejades en aquests casos.

Cada revisió de `expense_classifications` conserva els conceptes i els
identificadors de categoria anteriors i nous, el motiu, l’autor, l’instant
i la clau de reintent. Els noms de les categories es consulten al catàleg
local. La transacció comprova permisos, estat i versió després del bloqueig
de comunitat. Un reintent idèntic retorna el mateix identificador. Un
formulari desactualitzat requereix tornar a consultar la fitxa.

La vista `classified_expenses` aplica l’última classificació sense canviar
l’original, l’identificador, l’import, la data, el saldo ni les relacions
amb moviments i pagaments. La vista `current_expenses` continua excloent
les versions substituïdes i anul·lades. Els informes regenerats i l’execució
pressupostària reflecteixen la nova categoria dins el mateix període.
Les regles explícites d’emissor es mantenen.

Els abonaments de proveïdors i els exercicis tancats requereixen una decisió
separada. Aquesta operació no modifica quotes ni ordena devolucions.
