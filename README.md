# ComunitAPP

Plataforma web multicomunitat per gestionar comunitats de propietaris. La fase 0 proporciona l'estructura del monòlit modular, l'entorn de desenvolupament i una interfície en català amb dues comunitats fictícies.

## Arrencada local

Cal l'SDK de .NET 10, Node.js 24 amb npm i Docker amb el connector Compose. Des de l'arrel, crea el fitxer local i assigna un valor a `POSTGRES_PASSWORD` abans d'arrencar PostgreSQL.

```sh
cp .env.example .env
docker compose up -d --wait
```

A la terminal del backend, substitueix `<contrasenya local>` pel valor de `.env`. Si has modificat `POSTGRES_PORT`, ajusta també el port de la cadena de connexió.

```sh
ASPNETCORE_ENVIRONMENT=Development \
ASPNETCORE_URLS=http://127.0.0.1:5000 \
ConnectionStrings__Postgres='Host=127.0.0.1;Port=5432;Database=comunitapp;Username=comunitapp;Password=<contrasenya local>' \
dotnet run --project src/Api
```

Pots consultar [l'estat de l'API](http://127.0.0.1:5000/health), [la connexió a PostgreSQL](http://127.0.0.1:5000/health/ready) i [OpenAPI](http://127.0.0.1:5000/openapi/v1.json).

En una segona terminal, arrenca el client i obre [ComunitAPP](http://localhost:4200).

```sh
cd frontend
npm ci
npm start
```

## Compilació i proves

```sh
dotnet build ComunitApp.slnx --configuration Release
dotnet test ComunitApp.slnx --configuration Release

cd frontend
npm ci
npm run build
npm test -- --watch=false
```

Des de `frontend`, `npm run ng -- extract-i18n` permet extreure els missatges per traduir-los al castellà quan se'n prepari el catàleg. La [decisió d'arquitectura](docs/adr/0001-fonaments.md) documenta la tria de versions i l'abast de la fase.

## Identitat i comunitats

Per aplicar la migració inicial a PostgreSQL, exporta la cadena de connexió de l'API com a
`ConnectionStrings__Postgres` i executa aquestes ordres des de l'arrel.

```sh
dotnet tool restore
dotnet ef database update --project src/Infrastructure --startup-project src/Api
```

Amb la mateixa cadena de connexió exportada, pots arrencar l'API localment via HTTPS.

```sh
dotnet dev-certs https --trust
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=https://localhost:5001 dotnet run --project src/Api
```

La cookie de sessió i la d'antifalsificació requereixen HTTPS.
L'API exposa `GET /api/session/csrf`. Envia el token al header `X-CSRF-TOKEN` a
`POST /api/session/login` i `POST /api/session/logout`. Demana un token nou després
de canviar d'identitat. `GET /api/session/communities` retorna les pertinences de la sessió actual.

La prova d'integració s'activa amb `COMUNITAPP_TEST_POSTGRES` apuntant a una base de dades
de proves dedicada. Hi aplica les migracions i hi crea comptes i comunitats ficticis.

### Invitacions

Un administrador de la comunitat pot crear una invitació amb
`POST /api/communities/{communityId}/invitations` i el cos `{ "email": "persona@example.test" }`.
La resposta conté un token d'un sol ús que caduca al cap de 72 hores i que
s'ha de lliurar de manera privada a l'adreça convidada. L'API encara no està
connectada a un servei de correu.

La persona convidada envia el token a `POST /api/invitations/accept`. Si ja té compte,
primer ha d'iniciar sessió amb l'adreça convidada. Si és un compte nou, envia també
`password`. Les dues operacions requereixen el header `X-CSRF-TOKEN`.
L'aprovisionament dels primers administradors i les pantalles d'aquest flux
encara estan pendents.

El client de desenvolupament arrenca amb HTTPS a https://localhost:4200 i redirigeix
les peticions `/api` al backend HTTPS local del port 5001. Cal acceptar el certificat
local del servidor Angular o configurar-hi un certificat de confiança. El proxy de desenvolupament accepta el certificat autofirmat del backend local. La cookie
Secure es transmet sobre la connexió HTTPS del navegador. La previsualització
estàtica anterior necessita un reverse proxy cap a l'API per utilitzar les sessions.

### Assignació inicial d'administradors

L'operador del servidor pot assignar administració a un compte existent i confirmat
mitjançant una ordre local. Exporta la cadena de connexió i executa
`Setup__Email=... Setup__Scope=global dotnet run --project src/Api -- --setup-administrator`.
Per a administració local, usa `Setup__CommunityId` en lloc de `Setup__Scope`.
La pertinença a la comunitat ha d'existir prèviament. L'ordre finalitza sense arrencar
el servidor HTTP. L'alta del primer compte i la confirmació del seu correu continuen pendents
del procés inicial de lliurament d'invitacions.

Per crear el primer compte en una base de dades migrada sense usuaris, l'operador
pot afegir `Setup__CreateFirstAccount=true`, `Setup__Scope=global` i
`Setup__EmailOwnershipVerified=true` a l'ordre anterior, després de verificar
la titularitat del correu fora de l'aplicació. La contrasenya es proporciona amb
`Setup__Password` a l'entorn del procés i s'ha de retirar després de l'operació.
Evita posar-la a la línia d'ordres o en fitxers versionats. L'operació és
transaccional i serialitza execucions concurrents. Si ja hi ha usuaris,
la creació inicial queda rebutjada. Repetir l'assignació global al mateix
compte és idempotent.

## Separació i proves del backend

Domain defineix entitats i regles. Application conté els casos d'ús i les
interfícies dels serveis externs. Infrastructure implementa persistència,
Identity i transaccions. Api adapta HTTP i configura la injecció de dependències.
Vegeu [ADR 0004](docs/adr/0004-separacio-casos-us.md).

Les proves unitàries funcionen sense base de dades.

```sh
dotnet test tests/Application.Tests --configuration Release
```

Per executar també totes les proves HTTP amb base real, defineix
COMUNITAPP_TEST_POSTGRES amb una cadena de connexió a una base de dades dedicada
i executa la solució completa. La CI ja proporciona aquesta configuració.

Les classes base i la migració a controladors ASP.NET Core es documenten a [ADR 0005](docs/adr/0005-classes-base.md).
