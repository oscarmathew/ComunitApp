# ADR 0031 · Autenticació de dos factors (TOTP)

## Context

ADR 0002 defineix sessions amb cookies i ADR 0024 dona als administradors globals accés a totes les comunitats. La recuperació de contrasenya per correu ja existeix. Falta un segon factor que no depengui de cap proveïdor extern.

## Decisió

- El segon factor és un codi TOTP de sis dígits d’una aplicació d’autenticació (RFC 6238), amb el proveïdor d’ASP.NET Identity. La clau i els codis de recuperació es desen a les taules d’Identity existents; no hi ha migració.
- L’activació és en dos passos: es genera una clau nova (clau compartida i URI `otpauth://`) i s’activa en verificar un codi correcte. Mentre està activat no es pot regenerar la clau.
- En activar-lo es lliuren deu codis de recuperació d’un sol ús, que només es mostren una vegada. Es poden regenerar presentant un codi TOTP vàlid.
- L’inici de sessió amb el factor activat respon `{ twoFactorRequired: true }` i deixa una cookie temporal segura. `POST /api/session/two-factor` completa l’accés amb un codi TOTP o de recuperació. Els errors compten per al bloqueig d’Identity i el límit d’intents.
- Els administradors globals estan obligats a tenir-lo activat. Fins que no ho fan, l’API retorna HTTP 403 amb codi `twoFactor.setupRequired` a tot excepte `/api/session/*`. Els globals no el poden desactivar. L’opció `Security:RequireGlobalAdministratorTwoFactor` val `true` fora de Development i es pot configurar explícitament.
- Per a la resta de comptes és opcional. Desactivar-lo exigeix la contrasenya actual i elimina la clau.
- Les activacions, desactivacions, regeneracions i accessos amb codi de recuperació es registren al log sense secrets, amb el mateix criteri que la recuperació de contrasenya.
- No s’ofereix «recordar aquest dispositiu».

## Conseqüències

Cap canvi d’esquema. Els clients han d’acceptar resposta 200 al login i completar el segon pas. Els administradors locals poden ser obligats en una revisió posterior.
