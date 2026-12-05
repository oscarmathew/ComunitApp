# ADR 0005 · Classes base del backend

A petició de l'usuari, s'introdueixen tres classes abstractes amb responsabilitats
compartides que ja existeixen al projecte.

## BaseController

Api usa controladors ASP.NET Core amb rutes explícites i herència de
BaseController. La base comparteix la conversió Outcome → HTTP/ProblemDetails
i l'execució d'operacions d'escriptura amb comprovació CSRF prèvia.
Les rutes de sessió, comunitats, finques i invitacions conserven els seus
contractes. Els atributs d'autorització i rate limiting es defineixen a cada
controlador o acció. ASP.NET Core gestiona també el binding i la validació
estructural dels cossos JSON mitjançant ApiController.

## BaseLogic

Application comparteix l'accés al compte actual amb BaseLogic, que depèn
d'ICurrentAccount. CommunityService, PropertyService i InvitationService
hereten d'aquesta base. Els casos d'ús determinen els permisos i la validació.
SessionService i AdministratorService mantenen les seves dependències pròpies.

## BaseRepository

Infrastructure comparteix Context, consultes AsNoTracking i persistència
d'entitats noves a BaseRepository<TEntity>. Aquestes operacions són protegides.
CommunityRepository, PropertyRepository i InvitationRepository les reutilitzen.
Els ports específics continuen declarats a Application. Les implementacions
concretes especifiquen el filtre de comunitat, la projecció DTO i les
comprovacions d'administració dins de les actualitzacions SQL.

## Verificació

Passen 22 proves unitàries i 8 proves HTTP/arquitectura amb PostgreSQL real.
La prova d'arquitectura comprova els quatre controladors i les seves dependències.
La prova d'integració verifica també que les accions d'escriptura rebutgin
peticions sense CSRF abans de modificar dades.
