# ADR 0001 · Fonaments de ComunitAPP

Estat acceptat. Revisió del 5 de desembre de 2026.

## Context

ComunitAPP és una plataforma web multicomunitat. L'arquitectura ha de permetre
gestionar identitat, finques i operacions comunitàries amb aïllament de dades,
proves repetibles i desplegament controlat.

## Decisions

- La unitat de desplegament és un monòlit modular API-first.
- El backend utilitza C#, ASP.NET Core i .NET 10, EF Core, Npgsql,
  PostgreSQL 17, ASP.NET Core Identity, FluentValidation i Serilog.
- Els projectes són Domain, Application, Infrastructure i Api.
  Les dependències i responsabilitats es defineixen a l'ADR 0004.
- El frontend utilitza Angular 21, components standalone, Signals,
  Reactive Forms, Tailwind CSS 4 i components ZardUI com a codi font MIT.
  Les icones ng-icons 33 són compatibles amb aquesta versió d'Angular.
- La integració de tota la UI amb ZardUI i la seva validació es regeixen per
  l’[ADR 0008](0008-interficie-zardui.md).
- Les versions resoltes es conserven al lockfile d'npm i als fitxers de projecte.
  Qualsevol actualització verifica compatibilitat, build i proves.
- Docker Compose proporciona PostgreSQL privat per al desenvolupament.
  El port de la base de dades es vincula a loopback.
- La configuració i els secrets es proporcionen per entorn. El repositori
  conserva exemples de configuració sense credencials de producció.

## Contractes tècnics

- Api exposa controladors ASP.NET Core i DTOs explícits.
- Els errors HTTP utilitzen ProblemDetails amb codis estables.
- OpenAPI es publica en desenvolupament.
- GET /health comprova el procés. GET /health/ready comprova PostgreSQL.
- Les migracions EF es versionen i s'apliquen en un pas controlat. Amb
  `Database:MigrateOnStartup=true` l'API aplica les pendents abans d'escoltar
  peticions. El perfil local `Api` l'activa; per defecte és fals, i els tests i
  la producció no migren en arrencar. En producció es manté el pas separat amb
  credencials pròpies (ADR 0050).
- La connexió web de desenvolupament utilitza HTTPS i un proxy d'Angular
  cap a l'API HTTPS. La configuració es descriu al README.

## Producte i evolució

La interfície inicial és en català i els textos són extraïbles amb Angular i18n.
El castellà i Weblate s'integraran quan s'abordi la localització.
El selector recorda la preferència al navegador i valida l'accés amb l'API.

Les regles del pilot es tracten com a configuració de la comunitat.
PWA i eventual Capacitor reutilitzaran l'API en les fases corresponents.
L'autenticació d'una app nativa utilitzarà un flux estàndard OIDC amb PKCE
quan s'implementi aquella superfície.

## Verificació

La CI compila backend i frontend, executa les proves i proporciona PostgreSQL
real per a integració. El README documenta l'arrencada i les ordres locals.
La matriu de conformitat recull les verificacions arquitectòniques vigents.

## Documents relacionats

[Separació de capes](0004-separacio-casos-us.md) ·
[Regles d'escalabilitat](0006-escalabilitat-testabilitat-solid.md) ·
[Conformitat](../architecture/adr-0006-conformitat.md).
