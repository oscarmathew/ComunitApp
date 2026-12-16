# ADR 0051 · Estat d'alta de la comunitat

Estat: backend i interfície implementats. 15 de desembre de 2026. Pendent de
validar els mínims d'activació amb el pilot.

## Context

L'ADR 0042 defineix un assistent obligatori a pantalla completa per a les
comunitats noves. Cal desar i reprendre el progrés, reutilitzar els mòduls
existents i fer una activació explícita. Abans de construir la interfície, el
servidor ha de saber en quin estat és cada comunitat. També ha de calcular què
hi falta, sense que l'Angular decideixi res.

## Decisió

- Nova entitat de domini `CommunitySetup` (taula `CommunitySetups`, una fila per
  comunitat), amb aquests camps:
  - estat `Configuring` o `Active`;
  - pas actual i passos omesos;
  - versió optimista;
  - autor i instant de l'última desada i de l'activació.
- Les comunitats que ja existien en aplicar la migració queden `Active`
  i es marquen com a `IsLegacy`. Les comunitats noves les crea `CommunityService`
  en estat `Configuring` i amb el pas `general`.
- Si una comunitat no té fila d'alta, el sistema la tracta com a activa.
- Ordre dels passos:
  1. general
  2. finques
  3. persones
  4. coeficients
  5. junta
  6. comptes
  7. categories
  8. regles
  9. pressupost
  10. quotes
  11. invitacions
  12. resum
- **Mínims d'activació (proposta, pendent de validar amb el pilot):**
  - dades generals;
  - almenys una finca;
  - un joc de coeficients vàlid segons l'ADR 0035/0036.
- La resta de passos són recomanats i es poden ometre. Un pas que ja es compleix
  surt com a fet encara que s'hagi omès.
- El servidor calcula l'estat de cada pas a cada lectura, a partir de les dades
  reals, i en desa només el progrés de navegació.
  - El pas de persones exigeix que cada finca tingui titular.
  - El de pressupost distingeix un esborrany d'un pressupost aprovat.
- Endpoints `api/communities/{id}/setup`:
  - `GET` per llegir l'estat;
  - `PUT` per desar el progrés;
  - `POST activate` per activar.
- Comportament dels endpoints:
  - Només hi té accés l'administració de la comunitat, inclosos els
	administradors globals. Per a qualsevol altre usuari retornen 404.
  - Les escriptures exigeixen CSRF i la versió vigent; si la versió no coincideix,
	retornen 409.
  - Activar dues vegades és idempotent.
- L'accés a dades és tot LINQ i *fluent mapping* d'EF Core, i la migració és la
  generada per EF. La migració només conté SQL en dos punts, que EF no pot
  expressar:
  - la càrrega inicial de les comunitats existents;
  - un *trigger* que rebutja qualsevol canvi d'una fila ja activa i qualsevol
	canvi de `CommunityId` o `IsLegacy`.
- El bloqueig de navegació de l'assistent és només d'experiència d'usuari. Els
  permisos de cada mòdul continuen validant-se al servidor.
- Interfície:
  - Si la comunitat seleccionada és `Configuring`, el shell mostra l'assistent
    a pantalla completa en lloc de la navegació habitual. Les excepcions són el
    llistat de comunitats i les invitacions.
  - L'administració reprèn l'assistent al pas desat. Només pot continuar un pas
    obligatori quan està fet. Els passos opcionals pendents s'ajornen en
    continuar.
  - Les sortides són canviar de comunitat, tornar al llistat (administradors
    globals) i tancar la sessió.
  - Un 409 recarrega l'estat i n'informa. Activar demana confirmació i retorna
    al resum de la comunitat.
  - La resta de membres veu un avís que la comunitat s'està configurant. L'avís
    permet canviar de comunitat, acceptar una invitació o tancar la sessió.
  - En crear una comunitat, el botó «Obre l'assistent» hi porta directament.

## Conseqüències

- Es pot construir l'assistent d'interfície sobre un contracte estable i provat.
- La comprovació de mínims es fa abans d'actualitzar la fila. Una carrera
  mínima entre l'activació i un canvi simultani de coeficients és acceptable,
  perquè els coeficients tenen les seves pròpies validacions i historial.
- L'estat `Active` és definitiu. Per reobrir l'alta caldria una decisió nova.
- Les migracions generades amb `dotnet ef` reescriuen l'extensió `unaccent`
  sense esquema. Cal restaurar `HasPostgresExtension(modelBuilder, "public",
  "unaccent")` a la instantània, o els tests detecten canvis de model pendents.
