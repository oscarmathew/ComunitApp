# ADR 0007 · Persones i accés del propietari

Estat acceptat. Revisió del 5 de desembre de 2026.

## Persones

Person representa una fitxa gestionada dins d'una comunitat, amb clau composta
CommunityId/Id, nom obligatori i correu opcional. Una persona pot existir sense
compte d'aplicació. Les dades s'encapsulen al domini i es validen a Application.

Per a aquest increment, una mateixa persona física present en diverses comunitats
té fitxes separades. El vincle entre aquestes fitxes i el compte es modelarà
explícitament quan s'implementi l'accés del propietari.

Els administradors locals consulten i editen les fitxes de la seva comunitat.
Un administrador global necessita administració local per accedir a dades
personals. Els membres ordinaris accediran a dades pròpies mitjançant el portal.
L'API actual retorna 404 en accessos inaccessibles per llista o ID.
Les escriptures comproven administració de manera atòmica.

Llistes paginades, versions, CSRF, codis d'error i concurrència segueixen
els ADR 0004 a 0006. Les dades de proves són fictícies.

## Portal del propietari

L'usuari confirma accés convidat per consultar dades i rebuts propis, reportar
i seguir incidències, consultar calendari i actes i confirmar assistència.

El vincle verificat entre compte, persona i comunitat delimitarà cada permís.
Un compte pot tenir accés a diverses comunitats i finques. La titularitat,
la representació i els permisos informàtics es modelen separadament.

Cada funcionalitat del portal incorporarà autorització al servidor i proves
d'accés propi, accés aliè i separació entre comunitats. El disseny del vincle
i els seus canvis han d'evitar associacions automàtiques basades només en un correu.
Les titularitats preserven vigència i historial segons
l’[ADR 0009](0009-titularitats-historic.md).

[Identitat](0002-identitat-i-pertinenca.md) ·
[Regles d'arquitectura](0006-escalabilitat-testabilitat-solid.md).
