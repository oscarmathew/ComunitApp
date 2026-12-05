# ADR 0004 · Clean Architecture i casos d'ús

Estat acceptat. Revisió del 5 de desembre de 2026.

## Responsabilitats i dependències

| Capa | Responsabilitat | Dependències aprovades |
|---|---|---|
| Domain | Entitats, tipus i invariants de negoci | Biblioteques del runtime |
| Application | Casos d'ús, validació, permisos i ports | Domain, runtime i FluentValidation |
| Infrastructure | Persistència, Identity, criptografia i adaptadors externs | Application, Domain i tecnologies d'infraestructura |
| Api | HTTP, binding, CSRF, rate limiting, cookies i composició | Application, ASP.NET Core i Infrastructure al punt de composició |

Domain manté independència d'ASP.NET Core, EF Core i PostgreSQL.
Els controladors accedeixen als casos d'ús d'Application. Program compon
les implementacions. La comprovació de salut de PostgreSQL és un adaptador
d'Infrastructure.

## Casos d'ús i ports

Application s'organitza per funcionalitat. Els serveis són classes concretes
injectables, amb entrades i resultats explícits. Un servei es divideix en
casos d'ús independents quan acumula responsabilitats que evolucionen per separat.

Les interfícies descriuen límits de persistència, compte actual, sessions,
comptes convidats, tokens, transaccions i aprovisionament. Infrastructure
les implementa. Les consultes retornen DTOs i els ports exposen operacions
concretes.

Les invariants pertanyen a Domain. Application valida les entrades amb
FluentValidation i coordina els permisos i la transacció. Les regles pures
compartides del domini es reutilitzen en la validació.

Outcome expressa resultats i errors d'aplicació. Api els adapta a
respostes HTTP i ProblemDetails. El contracte d'errors es defineix a l'ADR 0006.

## Transaccions

Els límits transaccionals formen part del cas d'ús. Infrastructure implementa
l'abast i la persistència amb PostgreSQL. Disposar una transacció sense commit
desfà els canvis. Les garanties d'invitacions i aprovisionament són les de
l'ADR 0002.

Les operacions que comproven permisos o versions de manera atòmica mantenen
aquestes condicions a SQL. La comprovació compartida del cas d'ús i la garantia
final de persistència es complementen.

## Testabilitat i SOLID

- Cada capa assumeix una responsabilitat delimitada.
- Els ports permeten substituir serveis externs i persistència.
- Les interfícies són específiques de les capacitats que utilitzen els casos d'ús.
- Les classes derivades respecten els contractes de les bases.
- La composició resol les dependències al punt d'entrada.
- Les abstraccions s'introdueixen quan representen un límit o comportament real.

Application.Tests utilitza xUnit i NSubstitute per controlar els ports.
TimeProvider permet controlar el temps. Les regles del domini es proven
des dels camins públics de construcció i modificació.

Api.Tests comprova HTTP, arquitectura i contractes amb PostgreSQL real.
La CI executa tots dos projectes. Les dependències es verifiquen sobre
assemblatges, tipus, signatures, camps i codi intermedi.

[Classes base](0005-classes-base.md) ·
[Conformitat](../architecture/adr-0006-conformitat.md).
