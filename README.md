# ComunitAPP

Plataforma web multicomunitat per gestionar comunitats de propietaris. El monòlit modular inclou identitat, comunitats, finques i invitacions, amb interfície en català.

## Arrencada local

Cal l'SDK de .NET 10.0.405 o posterior de la sèrie 10, amb el runtime ASP.NET Core 10.0.16 o posterior de la sèrie 10. També calen Node.js 24 amb npm i Docker amb el connector Compose. Des de l'arrel, crea el fitxer local i assigna un valor a `POSTGRES_PASSWORD` abans d'arrencar PostgreSQL.

```sh
cp .env.example .env
docker compose up -d --wait
```

A la terminal del backend, substitueix `<contrasenya local>` pel valor de `.env`. Si has modificat `POSTGRES_PORT`, ajusta també el port de la cadena de connexió.

```sh
export ConnectionStrings__Postgres='Host=127.0.0.1;Port=5432;Database=comunitapp;Username=comunitapp;Password=<contrasenya local>'
dotnet tool restore
dotnet ef database update --project src/Infrastructure --startup-project src/Api
dotnet dev-certs https --trust
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=https://localhost:5002 dotnet run --project src/Api
```

Per depurar des de Visual Studio (F5), que no hereta l'`export` anterior, desa la cadena de connexió als secrets d'usuari (queden fora de Git i es carreguen en Development):

```sh
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=127.0.0.1;Port=5432;Database=comunitapp;Username=comunitapp;Password=<contrasenya local>" --project src/Api
```

Pots consultar [l'estat de l'API](https://localhost:5002/health), [la connexió a PostgreSQL](https://localhost:5002/health/ready) i [OpenAPI](https://localhost:5002/openapi/v1.json).

En una segona terminal, arrenca el client i obre [ComunitAPP](https://localhost:4290).

```sh
cd frontend
npm ci
npm start
```

## Compilació i proves

L'[assaig local de desplegament](docs/DESPLEGAMENT-LOCAL.md) arrenca el
portal, API, PostgreSQL privat i Mailpit amb Compose, dades fictícies i TLS
local. Inclou migració separada, comprovació del rol SQL i còpia xifrada
amb restauració aïllada. La [preparació per a Coolify i futur RAG](docs/adr/0056-preparacio-desplegament-i-rag.md)
descriu els límits d'aquest increment.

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
El perfil `Api` de `launchSettings.json` (Visual Studio i `dotnet run`) defineix
`Database__MigrateOnStartup=true` i aplica les migracions pendents en arrencar.
Fora d'aquest perfil, el valor per defecte és fals i cal executar
`dotnet ef database update`.

```sh
dotnet dev-certs https --trust
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=https://localhost:5002 dotnet run --project src/Api

```

La cookie de sessió i la d'antifalsificació requereixen HTTPS.
L'API exposa `GET /api/session/csrf`. Envia el token al header `X-CSRF-TOKEN` a
`POST /api/session/login` i `POST /api/session/logout`. Demana un token nou després
de canviar d'identitat. `GET /api/session/communities` retorna les pertinences de la sessió actual.

La prova d'integració s'activa amb `COMUNITAPP_TEST_POSTGRES` apuntant a una base de dades
de proves dedicada. Hi aplica les migracions i hi crea comptes i comunitats ficticis.

### Invitacions

Un administrador de la comunitat pot crear una invitació amb
`POST /api/communities/{communityId}/invitations` i el cos
`{ "personId": "<id-persona-existent>", "email": "persona@example.test" }`.
La persona ha d’existir en aquella comunitat i no tenir cap compte vinculat.
Una persona pot existir sense usuari; tot accés comunitari exigeix persona.
El correu d’accés pot diferir del de contacte i no s’utilitza per deduir vincles.
La resposta conté un token d'un sol ús que caduca al cap de 72 hores i que
s'ha de lliurar de manera privada a l'adreça convidada. L'API encara no està
connectada a un servei de correu.

La persona convidada envia el token a `POST /api/invitations/accept`. Si ja té compte,
primer ha d'iniciar sessió amb l'adreça convidada. Si és un compte nou, envia també
`password`. Les dues operacions requereixen el header `X-CSRF-TOKEN`.
La UI ofereix **Usuaris** als administradors locals: llista totes les persones,
invitació vinculada, revocació, activació/desactivació amb motiu i historial.
Desactivar afecta només aquella comunitat i conserva persona i titularitats.
Només un administrador global pot nomenar o retirar administradors de comunitat,
a **Comunitats → Administradors de comunitat**. No es modifiquen rols globals.
L’acceptació és a **Accepta una invitació**. El servei de correu és pendent.

El client de desenvolupament arrenca amb HTTPS a https://localhost:4290 i redirigeix
les peticions `/api` al backend HTTPS local del port 5002. Cal acceptar el certificat
local del servidor Angular o configurar-hi un certificat de confiança. El proxy de desenvolupament accepta el certificat autofirmat del backend local. La cookie
Secure es transmet sobre la connexió HTTPS del navegador. La previsualització
estàtica anterior necessita un reverse proxy cap a l'API per utilitzar les sessions.

### Assignació inicial d'administradors

L'operador del servidor pot assignar administració a un compte existent i confirmat
mitjançant una ordre local. Exporta la cadena de connexió i executa
`Setup__Email=... Setup__Scope=global dotnet run --project src/Api -- --setup-administrator`.
Per a administració local, usa `Setup__CommunityId` en lloc de `Setup__Scope`.
La pertinença a la comunitat ha d'existir prèviament. L'ordre finalitza sense arrencar
el servidor HTTP. El procediment següent permet l'alta del primer compte.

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

## Versions, errors i paginació

Les comunitats i finques retornen un camp `version`. Les edicions envien
aquest valor dins del cos JSON. Una versió obsoleta retorna HTTP 409 amb
`code=resource.conflict`. Angular conserva el missatge i ofereix recàrrega.
Com a transició, els clients antics que ometen la versió assumeixen 1.
Després de la primera edició hauran de llegir i enviar la versió actual.

Les llistes de comunitats i finques mantenen el cos com a array i accepten
`page`, `pageSize` i `search`. La mida per defecte és 50 i el màxim és 100.
La pàgina mínima és 1 i la màxima és 1000000. L'ordenació és per nom i ID.
Una pàgina amb menys elements que pageSize indica el final. Angular incorpora
navegació anterior/següent. Un array amb exactament pageSize elements pot tenir
una pàgina posterior buida. Els clients han de navegar explícitament per les
pàgines quan necessiten recórrer la llista completa.

ProblemDetails inclou `code`. Els errors de validació tenen
`code=validation.failed` i codis per camp a `errors`, traduïbles a Angular.

## Claus compartides i diverses instàncies

La migració ArchitectureHardening afegeix versions inicialitzades a 1,
índexs per llistes i la taula DataProtectionKeys. Aplica-la abans d'arrencar
la nova API. El canvi de repositori de claus pot requerir iniciar sessió de nou
a les sessions creades amb claus efímeres anteriors.

Totes les instàncies comparteixen la base de dades i el nom d'aplicació
ComunitApp. Configura `DataProtection__CertificatePath` amb un certificat
PFX amb clau privada muntat de manera privada, i proporciona
`DataProtection__CertificatePassword` amb el gestor de secrets del desplegament.
Les claus es xifren amb aquest certificat abans de persistir-les a PostgreSQL.

`Deployment__ReplicaCount` indica el nombre previst d'instàncies. Un valor
superior a 1 exigeix el certificat a l'arrencada. El nombre mínim és 1.
Els certificats actual i anterior requereixen clau privada i la rotació
requereix configurar el certificat actual. El desenvolupament local
amb una instància pot utilitzar el repositori sense certificat.

Per rotar el certificat, distribueix primer l'antic i el nou a totes les
instàncies. Configura el nou a CertificatePath i l'antic a
`DataProtection__PreviousCertificatePath`, amb la seva contrasenya a
`DataProtection__PreviousCertificatePassword`. Conserva l'antic mentre les
claus que protegeix continuïn essent necessàries per a cookies o tokens vigents.
Verifica la lectura entre instàncies abans de retirar-lo i conserva els certificats
necessaris amb les còpies de seguretat. Data Protection manté la rotació de claus.
Les migracions s'executen en un pas de desplegament controlat.

Les futures tasques en segon pla requeriran coordinació i idempotència abans
d'habilitar-ne l'execució distribuïda. Actualment l'aplicació no té tasques
de negoci en segon pla.

### Titularitats i extensió PostgreSQL

L'increment de titularitats es descriu a [l'ADR 0009](docs/adr/0009-titularitats-historic.md).
La migració `20261205133408_OwnershipHistory` necessita `btree_gist` a l'esquema
`public`. La connexió que executa les migracions ha de poder instal·lar aquesta
extensió; l'aplicació en execució no n'ha de gestionar la instal·lació.
La restricció d'exclusió SQL de la migració protegeix contra períodes duplicats
sota concurrència. Cal preservar-la en canvis posteriors de l'esquema.

Des de **Finques → Titularitats**, l'administrador local pot registrar diversos
titulars i finalitzar-ne els períodes, conservant l'històric. L'alta també admet
la data final per incorporar períodes antics ja tancats sense alterar el període
vigent. La data final és
l'últim dia inclòs. Les altes de persones i de comptes continuen sent fluxos separats.

### Rectificació de titularitats

Des de **Finques → Titularitats → Rectifica**, l'administrador local pot corregir
persona i dates amb motiu obligatori. L'original es conserva marcat com a
rectificat, i **Historial de rectificacions** mostra autor, instant, motiu i
instantànies. Vegeu [ADR 0010](docs/adr/0010-rectificacio-titularitats.md).

Cal aplicar `20261206054246_OwnershipCorrections` i actualitzar l'API i el frontend
conjuntament. Els clients anteriors no interpreten `IsSuperseded`; les futures
consultes de titularitat efectiva han d'excloure aquests originals rectificats.
La migració preserva els registres previs. El rollback es rebutja si ja hi ha
rectificacions, per evitar perdre auditoria o restaurar una exclusió incompatible.

Des de **Persones → Finques**, l'administrador local consulta els habitatges,
locals i l'històric de titularitats d'una persona, amb cerca i paginació.
Els registres rectificats estan identificats i no impliquen titularitat corregida.

### Model de coeficients

Els administradors locals disposen de Configuració → Model de coeficients,
amb percentatges per defecte o pesos relatius. Cada configuració explícita
conserva motiu, autor, instant i versió. La migració CoefficientPolicy afegeix
l'historial; el rollback es bloqueja després de registrar-hi revisions.
Vegeu [ADR 0011](docs/adr/0011-model-coeficients.md). Els valors es gestionen a Finques → Coeficient,
amb historial i precisió de sis decimals (ADR 0012). Encara no hi ha càlculs
de repartiment. Canviar el model deixa els valors pendents per al nou model;
els anteriors romanen a l’historial.

### Taules de gestió

Finques, Persones, Titularitats i Finques per persona comparteixen les taules
oficials ZardUI. Pots triar densitat compacta, estàndard o confort i mida de
pàgina (10/25/50/100); la UI store recorda aquestes preferències al navegador.
L'ordenació actua sobre el conjunt de resultats al servidor, abans de paginar.
La navegació detecta si hi ha més resultats, sense mostrar totals desconeguts.
Els endpoints mantenen la llista anterior i admeten window=true per obtenir
{items, page, pageSize, hasNext}, sortBy amb columnes permeses i descending.

### Revisió de coeficients

A **Finques → Revisa coeficients** pots consultar els totals de tota la
comunitat i les finques pendents per al model actual. La taula admet cerca,
filtre de pendents i ordenació, i permet obrir la configuració de cada finca.
Un total coherent no habilita encara repartiments: caldran regles de despesa
i participants. GET `/api/communities/{communityId}/coefficient-review`, només
per a administració local. Vegeu [ADR 0013](docs/adr/0013-revisio-coeficients.md).

### Categories de despesa

La pestanya **Economia → Despeses** permet als administradors locals crear i editar categories
amb nom únic dins de la comunitat i descripció opcional. Cada canvi requereix
motiu i conserva les dades anteriors, autor i instant a **Historial**.
Taula ZardUI amb cerca, ordre, densitat i paginació també en mòbil.
Aplica la migració `ExpenseCategories` abans d'actualitzar l'API; el rollback
es bloqueja després de registrar categories per preservar-ne l'historial.
El catàleg no genera despeses ni repartiments. Vegeu [ADR 0014](docs/adr/0014-categories-despesa.md).

### Migració dels accessos existents

Abans d’aplicar `20261208214503_RequireCommunityPersonAndAccessAudit`, atura les
escriptures i fes una còpia de seguretat. Aplica primer
`20261208214042_PrepareCommunityPersonLinks`, prepara i revisa un mapa explícit
entre cada pertinença i una persona existent de la mateixa comunitat, i informa
`CommunityMemberships.PersonId`. Després aplica la migració final i inicia l’API
nova. Si falta algun vincle vàlid, la migració s’atura. No crea persones ni dedueix
vincles per correu. Les invitacions antigues sense persona queden inhabilitades.
La reversió està protegida per conservar vincles i auditoria. Vegeu [ADR 0021](docs/adr/0021-usuaris-vinculats-persones.md).


### Càrrecs de junta

Configuració de comunitat → Càrrecs de junta, només administradors locals actius.
President obligatori per confirmar; càrrecs addicionals definibles i assignació
sobre persones existents, amb o sense usuari. Una persona pot tenir diversos
càrrecs. Prepara/desa esborrany sense canviar la junta vigent; confirma la junta
completa per registrar una renovació. Historial de només lectura i motiu obligatori.
La integració amb actes emmagatzemades queda pendent del mòdul de documents.

API local: `GET/POST /api/communities/{communityId}/board`,
`GET .../board/history?page=1&pageSize=50` i `GET .../board/history/{revisionId}`.
POST amb CSRF, version, confirm, effectiveOn (YYYY-MM-DD), reason i seats
(roleId, name, personId nullable). El càrrec president té identificador incorporat
`b0a00000-0000-4000-8000-000000000001`. Conflictes de versió retornen 409.
Migració CommunityBoardHistory, sense seeds; historial protegit contra modificació,
esborrat i rollback destructiu. Vegeu [ADR 0022](docs/adr/0022-carrecs-junta-i-historial.md).


### Continuïtat del 9 de desembre

Veïns agrupa fitxes, titularitats i accés digital. Un administrador global pot
crear una comunitat, entrar-hi, crear la persona del primer administrador,
convidar-la des d’Accés digital i nomenar-la administradora després d’acceptar.
No cal crear una persona per a l’actor global. Els càrrecs de junta segueixen
separats dels permisos de l’app. Vegeu ADR 0023/0024.

Abans d’iniciar l’API actualitzada, aplica totes les migracions, inclosa
AccentInsensitivePersonSearch (`unaccent` a l’esquema `public`) i
PreserveArchiveHistory. Aquesta última protegeix l’auditoria d’arxiu i bloqueja
rollbacks destructius quan hi ha historial. El servidor necessita permisos per
crear l’extensió PostgreSQL durant la migració. No hi ha dependències npm/NuGet noves.


### Pilot fictici per API

`scripts/seed-pilot.ps1` crea una comunitat fictícia amb 8 finques (6 habitatges,
2 locals), 10 persones i 11 titularitats. Inclou cotitularitat, una persona amb
més d’una finca i un període històric tancat. No crea comptes ni pertinences.
Requereix un administrador global i una API amb les migracions aplicades.

```powershell
$credentials = Get-Credential
./scripts/seed-pilot.ps1 -Email $credentials.UserName -Password ($credentials.GetNetworkCredential().Password) -BaseUrl 'https://localhost:5002'
```

Ajusta BaseUrl al servidor real de proves (el valor per defecte de l’script és
https://localhost:5011). Únicament per bases amb dades fictícies. Es conserva
UTF-8 amb BOM per als noms amb accents.

Si ja hi ha una comunitat amb el mateix nom, l’script no escriu res. Això també
passa si una execució anterior es va interrompre: no valida ni completa un
pilot parcial. En aquest cas cal revisar-lo manualment o donar un altre nom
fictici amb CommunityName. La càrrega completa no és una transacció única.
Validat amb PowerShell 7.5 sobre una API HTTPS i PostgreSQL temporals: 8/10/11,
accents preservats, reexecució sense duplicats i errors HTTP contextualitzats.

## Mandats SEPA

L’API de mandats requereix `Sepa__IbanEncryptionKey` per registrar IBAN.
Configura una clau aleatòria de 32 bytes codificada en Base64, pròpia de
l’entorn. Desa-la al gestor de secrets i preveu-ne la còpia i restauració
separades de PostgreSQL. Conserva la mateixa clau entre reinicis. La rotació
dels IBAN ja xifrats requereix una migració de claus.

El registre consulta i retorna únicament els quatre darrers dígits de l’IBAN.
El flux de registre i revocació és accessible des de l’API. La gestió a la UI
i la preparació de lots encara estan pendents.
