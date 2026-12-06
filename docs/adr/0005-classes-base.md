# ADR 0005 · Classes base del backend

Estat acceptat. Revisió del 5 de desembre de 2026.

## BaseController

Api utilitza controladors ASP.NET Core amb rutes explícites. Tots els controladors
de l'API hereten de BaseController, amb ApiController.

La base comparteix la conversió Outcome a HTTP/ProblemDetails i l'execució
d'escriptures amb comprovació CSRF prèvia. ASP.NET Core gestiona el binding
i la validació estructural. Els atributs d'autorització i rate limiting
es defineixen al controlador o a l'acció corresponent.

Cada acció delega la decisió de negoci al cas d'ús. Les rutes i DTOs tenen
contractes explícits i proves HTTP.

## BaseLogic

BaseLogic depèn d'ICurrentAccount i proporciona accés protegit al compte
actual, l'identificador i l'estat d'autenticació.

CommunityService, PropertyService, PersonService, PersonOwnershipService,
OwnershipService i InvitationService reutilitzen aquesta base.
Els casos d'ús determinen els permisos i la validació. Els serveis amb altres
dependències, com SessionService i AdministratorService, utilitzen composició
directa de les capacitats que necessiten.

## BaseRepository

BaseRepository<TEntity> comparteix el context EF, les consultes AsNoTracking
i la persistència d'entitats noves mitjançant operacions protegides.

Els repositoris concrets implementen els ports d'Application i defineixen
filtres de comunitat, projeccions DTO, paginació, control de versió i garanties
transaccionals. Les altes condicionades a permisos utilitzen INSERT SELECT.
Les edicions condicionades utilitzen predicats d'administració i versió.

## Regles d'evolució

Les bases conserven responsabilitats petites i compartides.
Les regles específiques es defineixen als casos d'ús o repositoris concrets.
La composició s'utilitza per afegir comportaments independents.
Els contractes i precondicions de la base es conserven en les classes derivades.

## Verificació

Les proves descobreixen tots els controladors d'ASP.NET Core i comproven
la seva herència i dependències. Els contractes HTTP cobreixen CSRF
i resultats. Les proves de persistència verifiquen també els filtres
de comunitat i les escriptures atòmiques.

[Separació de capes](0004-separacio-casos-us.md) ·
[Regles de persistència](0006-escalabilitat-testabilitat-solid.md).
