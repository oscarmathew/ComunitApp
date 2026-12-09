# ADR 0014 · Catàleg de categories de despesa

Estat acceptat. 7 de desembre de 2026.

## Abast

Cada comunitat disposa d'un catàleg propi per identificar conceptes com aigua,
electricitat o manteniment. El catàleg prepara les futures regles de despesa.
No registra imports, pressupostos, participants, exempcions ni repartiments.
No aplica automàticament particularitats del pilot o del tipus de finca.

ExpenseCategory conserva CommunityId/Id, nom de fins a 100 caràcters,
descripció opcional de fins a 1.000 i versió optimista. Nom retallat i clau
NormalizedName amb ToUpperInvariant. La clau única CommunityId/NormalizedName
impedeix repetir un nom dins d'una comunitat sense distingir majúscules.
El mateix nom pot existir en comunitats diferents. Descripció buida: null.

Només s'aplica el criteri existent d'administració local per gestionar
configuració de comunitat. Els membres i els administradors globals sense
administració local no poden consultar ni editar aquest catàleg. Les futures
consultes del portal tindran el seu contracte separat.

## Historial i transaccions

Cada alta i edició desa ExpenseCategoryRevision amb instantànies de nom i
descripció, versió, motiu obligatori, actor i instant UTC. Les dades d'auditoria
provenen de la sessió i TimeProvider; no les decideix el client. Els instants
no poden precedir una revisió anterior. No es registren edicions sense canvis.
No hi ha operacions d'edició/esborrat de revisions ni d'esborrat de categories.

Alta/edició i inserció de revisió formen una sola transacció. Les escriptures
SQL comproven comunitat i administració en la mateixa sentència i, per editar,
la versió esperada. Si falla la inserció d'auditoria, es reverteix també el
canvi de categoria. La versió única per categoria protegeix l'historial.
La FK composta de revisió a categoria impedeix referències entre tenants.
FK Restrict per a comunitat, categoria i actor. La migració rebutja rollback
si existeix historial, per preservar-lo.

El port distingeix DuplicateName de Conflict: el primer torna validació de
camp (400); una versió obsoleta torna 409. No convertir una col·lisió de noms
en un missatge fals d'edició concurrent. La UI conserva les entrades en ambdós
casos. Dues edicions sobre la mateixa versió no poden guanyar alhora.

## Arquitectura i UI

Domini amb invariants i setters privats. ExpenseCategoryService hereta
BaseLogic i consumeix IExpenseCategoryRepository, identitat, política d'accés
i TimeProvider. Infrastructure implementa el port amb EF/PostgreSQL i
BaseRepository. ExpenseCategoryController hereta BaseController i adapta HTTP,
amb autorització i CSRF en POST/PUT. Cap entitat EF s'exposa com a resposta.

La secció Despeses mostra el catàleg amb una taula ZardUI en totes les amplades,
cerca per nom, ordre remot, densitat persistent i paginació amb lookahead.
Les vistes de llista, alta, edició i historial són excloents. Cancel·lar o
acabar una edició torna a la llista sense obrir una alta en blanc. L'historial
mostra cada instantània i permet paginar, amb instants a la zona de comunitat.
Canviar de comunitat neteja el formulari i descarta respostes antigues.
La secció es carrega sota demanda i es mostra només a administració local.

## Verificació

Proves de normalització, validació, actor/temps injectats i versions.
PostgreSQL real cobreix duplicats, dues edicions concurrents, rollback d'un
error d'auditoria, FK composta, noms independents entre comunitats, revocació,
filtres/pàgines i protecció del rollback de migració. HTTP cobreix CSRF,
aïllament i denegació a membres/globals. Angular cobreix modes separats,
versions, duplicats i formularis, historial i canvis de context.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
