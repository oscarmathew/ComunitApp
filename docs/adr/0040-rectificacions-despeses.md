# ADR 0040 — Rectificacions i anul·lacions de despeses manuals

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

Queden fora d’aquest flux els abonaments de proveïdors, les despeses
vinculades o amb pagaments actius i les quotes. Cal definir el tractament
dels exercicis tancats abans d’implementar el tancament comptable.
