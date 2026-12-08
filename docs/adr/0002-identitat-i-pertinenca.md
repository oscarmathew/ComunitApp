# ADR 0002 · Identitat, pertinences i permisos

Estat acceptat. Revisió del 5 de desembre de 2026.

## Identitat i sessions

ASP.NET Core Identity gestiona comptes, contrasenyes, bloqueig per compte,
sessions i proveïdors estàndard de tokens. L'accés exigeix correu confirmat.

Les cookies de sessió són Secure, HttpOnly i SameSite Lax. Les escriptures
web requereixen X-CSRF-TOKEN, obtingut a GET /api/session/csrf. Després d'un
canvi d'identitat, el client demana un token nou. Api retorna errors HTTP
d'autenticació i autorització.

L'accés i l'acceptació d'invitacions comparteixen un límit de deu peticions
per minut i IP a cada instància. El bloqueig d'Identity es conserva a la
base de dades compartida. Les claus de protecció de cookies i tokens es
gestionen segons l'ADR 0006.

## Pertinences i matriu de permisos

CommunityMembership té clau composta CommunityId/UserId i claus foranes
a comunitat, compte i persona de la mateixa comunitat. PersonId és obligatori;
una persona pot no tenir compte, però tot accés comunitari té persona (ADR 0021).
Un compte pot pertànyer a diverses comunitats amb un vincle local a cadascuna.
L'estat IsEnabled es comprova també amb sessions obertes.
La identitat i les pertinences es comproven al servidor.

| Operació | Administrador global | Administrador local | Membre |
|---|---|---|---|
| Consultar comunitats i finques | Totes | Les seves comunitats | Les seves comunitats |
| Crear comunitats | Permès | Requereix també rol global | Requereix rol global |
| Editar dades generals d'una comunitat | Requereix administració local | La seva comunitat | Requereix administració local |
| Crear i editar finques | Requereix administració local | La seva comunitat | Requereix administració local |
| Emetre invitacions | Requereix administració local | La seva comunitat | Requereix administració local |

GlobalAdministrator és un rol tècnic d'Identity. L'administració local es
desa a la pertinença. Els dos nivells poden coexistir en un compte.
Crear una comunitat conserva aquests nivells independents.

CommunityAccessPolicy agrupa les comprovacions compartides. Cada cas d'ús
declara el permís necessari. Les operacions SQL d'escriptura comproven
l'administració local de manera atòmica. Els detalls inaccessibles i els
inexistents utilitzen la mateixa resposta 404.

Les capacitats retornades per l'API guien la interfície. El servidor aplica
els permisos a cada operació. Els càrrecs estatutaris tenen un model separat
dels permisos informàtics quan s'incorporin al producte.

## Invitacions

- L'alta ordinària és per invitació.
- El token és aleatori criptogràficament, d'un sol ús i amb 72 hores de vigència.
- La base de dades desa el resum SHA-256 del token.
- La resposta que lliura el token utilitza Cache-Control no-store.
- Una invitació requereix una persona preexistent i crea una pertinença de membre
  vinculada exactament a aquella persona. No es vincula per coincidència de correu.
- Un compte existent ha d'acceptar amb la sessió del correu convidat.
- Un compte nou tria contrasenya i es crea dins de la transacció d'acceptació.
- L'acceptació comprova caducitat, estat i administració vigent de l'emissor.
- Consum del token, alta del compte i pertinença comparteixen transacció.
- Una acceptació fallida desfà els canvis. Una reutilització es rebutja.

El lliurament ha d'arribar privadament a l'adreça convidada abans d'utilitzar
el token com a prova de control del correu. El flux actual ofereix un codi
per a lliurament manual. El servei de correu és una integració futura.

## Aprovisionament inicial

L'ordre local de l'operador permet assignar administració global a un compte
confirmat, o administració local a una pertinença existent.

La creació del primer compte requereix base de dades sense usuaris,
abast global, contrasenya per entorn i declaració explícita de verificació
externa de la titularitat del correu. L'operació és transaccional i utilitza
un bloqueig assessor PostgreSQL. Repetir l'assignació global és idempotent.
El README defineix les opcions de l'ordre.

## Condicions de producció

La recuperació per correu i el lliurament automàtic es concretaran amb el
proveïdor autoritzat. MFA serà obligatori per als perfils privilegiats abans
de producció. Aquests fluxos s'incorporaran amb les seves proves abans
d'habilitar-los.

## Verificació

Les proves cobreixen sessions, CSRF, permisos globals i locals, accés
creuat, invitacions, rollback, ús únic, concurrència i aprovisionament inicial.
Les proves de navegador validen accés i invitacions amb comptes ficticis.

[Transaccions i claus compartides](0006-escalabilitat-testabilitat-solid.md) ·
[Conformitat](../architecture/adr-0006-conformitat.md).

## Separació de l'administració global i el context comunitari

Comunitats és una secció d'administració global, fora del menú i de les
targetes de la comunitat activa. El catàleg global permet consultar, crear
i obrir comunitats. Obrir-ne una selecciona explícitament el context i mostra
el seu inici. Crear no concedeix administració local ni entra automàticament
a la nova comunitat. Configuració és una secció de la comunitat activa,
visible als seus administradors locals, amb dades generals i model de coeficients.

Aquesta separació de navegació no canvia la matriu d'autorització. L'API
continua filtrant el catàleg segons el compte i protegint les altes globals
i les edicions locals. La resposta de llista existent es conserva; window=true
incorpora paginació amb lookahead i ordenació per nom sense ampliar l'accés.

## Gestió local d'usuaris · revisió del 8 de desembre

L'ADR 0021 afegeix la secció Usuaris: consulta local, invitació des d'una persona,
revocació i activació/desactivació amb motiu/versió/auditoria. Les persones sense
accés digital es mantenen íntegres. L'administració de plataforma és independent.
Només els administradors globals poden nomenar o retirar administradors de
comunitat, des del catàleg global. La gestió local no pot modificar aquests
rols ni desactivar altres administradors. L’ordre local d’operador es conserva
per preparació inicial auditada.
