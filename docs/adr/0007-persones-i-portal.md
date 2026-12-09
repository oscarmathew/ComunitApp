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

## Consulta de finques des d'una persona

L'administrador local pot consultar les finques i tots els períodes de titularitat
vinculats a una fitxa mitjançant GET /api/communities/{communityId}/people/{personId}/ownerships.
La persona i les files es comproven dins de la comunitat i amb administració local.
Un recurs inaccessible retorna 404. La consulta és paginada, filtrable pel nom
de finca i ordenada per nom, data inicial descendent i identificador de titularitat.

PersonOwnershipService depèn d'un port de lectura IPersonOwnershipReader i del
port de persones per verificar el recurs pare. OwnershipRepository implementa
la projecció amb SQL via EF, amb una nova comprovació d'administració. Aquest
port de lectura no exposa escriptures. L'API no retorna entitats de persistència.

La UI Persones → Finques és una vista pròpia de consulta, sense formulari d'alta
o edició. Inclou habitatges, locals, dates i la marca Rectificada; els originals
rectificats es mostren només com a historial segons ADR 0010. La consulta es carrega
sota demanda i conserva les garanties d'aïllament i respostes obsoletes del client.
No requereix un compte d'aplicació per a la persona ni concedeix accés al portal.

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

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.

### Veïns i selecció en viu · 9 de desembre de 2026

Veïns agrupa la fitxa de persona, les seves finques i l’accés digital opcional.
La invitació/activació es gestiona des de la fila de la persona, amb vistes
separades; no hi ha una alta de compte desvinculada de persona. Els subpanells
d’accés tenen ruta per recuperar-los amb enrere/endavant o recàrrega, sense
incloure codis ni dades de formulari a la URL.

La cerca de persones és literal, insensible a majúscules i accents i paginada
al servidor. Infrastructure utilitza l’extensió PostgreSQL estàndard `unaccent`,
instal·lada explícitament a `public` i mapejada a EF; no afegeix dependències
NuGet/npm ni normalització de noms al Domain. Es manté el nom original. `%`,
`_` i barra inversa es tracten com text, no com comodins de cerca.

El selector de titulars envia la cerca en viu amb una espera de 200 ms, una
pàgina de 50 resultats i navegació explícita. No descarrega totes les persones.
En escriure es desfà la selecció anterior i s’ignoren respostes de cerques o
comunitats anteriors. Les persones arxivades no són candidates noves.
