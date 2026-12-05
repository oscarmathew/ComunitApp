# ADR 0004 · Casos d'ús i inversió de dependències

La refactorització trasllada els casos d'ús de sessió, comunitats, finques,
invitacions i aprovisionament d'administradors a Application.

Domain conté les entitats i les regles pròpies del domini. La invitació
defineix si es pot acceptar en un instant determinat. Application coordina
validació, permisos, repositoris i transaccions. Només referencia Domain
i biblioteques del runtime. Els seus resultats expressen errors d'aplicació,
i Api els converteix a HTTP i ProblemDetails.

Application declara interfícies específiques per a repositoris, compte actual,
sessions, comptes convidats, tokens i aprovisionament. Infrastructure les implementa
amb EF Core, PostgreSQL, Identity, criptografia i HttpContextAccessor. Api conserva
rutes, binding de peticions, CSRF, rate limiting, cookies i composició de dependències.
La comprovació de salut de PostgreSQL queda a Infrastructure.

Els repositoris exposen operacions concretes i DTOs. Les actualitzacions tornen
a comprovar l'administració local dins del mateix SQL que modifica les dades.
L'acceptació d'invitacions conserva una transacció compartida amb Identity i
la comprovació atòmica de caducitat, estat i administració de l'emissor.
Disposar una transacció sense commit desfà els canvis. L'aprovisionament conserva
el bloqueig assessor PostgreSQL. Aquest canvi no modifica l'esquema de dades.

Els serveis d'Application són classes concretes injectables. Les interfícies
corresponen als límits externs que cal substituir en proves. S'utilitza xUnit
i NSubstitute al projecte Application.Tests per controlar aquests límits,
i TimeProvider per controlar el temps. La dependència NSubstitute és exclusiva
de les proves. Api.Tests manté les proves HTTP amb PostgreSQL real i comprova
també la separació de dependències dels handlers. La solució i la CI executen
tots dos projectes de proves.

L'ADR 0006 amplia les dependències aprovades d'Application amb FluentValidation per a validació d'entrades. Les proves d'arquitectura comproven aquesta llista explícita.
