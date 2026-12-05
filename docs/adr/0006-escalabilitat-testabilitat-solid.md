# ADR 0006 · Escalabilitat, testabilitat i SOLID

Estat acceptat. Revisió del 5 de desembre de 2026.

Les garanties aplicables a les funcionalitats actuals estan implementades
i verificades. La matriu de conformitat recull les proves i l'abast.
Les condicions dels mòduls futurs s'apliquen abans d'habilitar aquells mòduls.

## Context

ComunitAPP evoluciona com a monòlit modular amb dependències orientades
al domini. Aquest ADR fixa les regles de consistència, creixement i verificació
que complementen els ADR 0001 a 0005.

## Domini i validació

- Les entitats tenen construcció i modificació controlades.
- Les invariants es comproven en els camins públics del domini.
- Una modificació invàlida conserva l'estat anterior.
- Les propietats que representen dades de negoci tenen mutació restringida.
- PropertyKind representa explícitament els tipus de finca.
- Els conceptes amb regles i igualtat pròpies s'agrupen en value objects
  quan s'incorporen al model.
- FluentValidation valida les entrades d'Application i reutilitza les regles
  pures del domini. Els validators són independents d'HTTP i persistència.

## Contracte d'errors

Api utilitza ProblemDetails amb un camp code estable.

| Situació | HTTP | Codi |
|---|---|---|
| Petició invàlida | 400 | request.invalid |
| Validació d'entrada | 400 | validation.failed |
| Autenticació necessària | 401 | authentication.required |
| Accés denegat | 403 | access.denied |
| Recurs inaccessible o inexistent | 404 | resource.notFound |
| Conflicte de versió o persistència | 409 | resource.conflict |
| Límit de peticions assolit | 429 | request.rateLimited |
| Error general | Segons el context | request.failed |

Els errors de validació tenen un diccionari errors amb camps i codis,
com community.name.invalid, community.timeZone.invalid o property.kind.invalid.
El binding estructural utilitza request.field.invalid.
Els errors d'Identity exposats pel flux d'alta tenen el prefix identity.
Angular associa els codis amb missatges traduïbles i conserva un missatge
general quan el codi requereix tractament addicional.

## Concurrència optimista

Community, Property, Person i Ownership tenen una propietat Version de tipus long,
inicialitzada a 1. Les lectures retornen aquesta versió.
El client envia la versió llegida en una edició.

L'actualització comprova, dins de la mateixa sentència SQL, identificador,
comunitat quan correspongui, administració local i versió esperada.
Un canvi correcte incrementa Version. Un registre accessible amb versió
obsoleta produeix un conflicte 409. Un registre inaccessible retorna 404.

Els canvis amb entitats seguides per EF també incrementen la versió i
utilitzen el token de concurrència. Els repositoris que utilitzen
ExecuteUpdate inclouen el predicat i l'increment explícits.

La versió d'entrada ha de ser positiva i permetre l'increment sense
desbordament. La migració assigna Version=1 a les dades existents.
Durant la transició, ometre la versió assumeix 1. Els clients han de llegir
i enviar la versió actual per continuar editant després del primer canvi.

Angular envia la versió carregada, mostra el conflicte i ofereix recàrrega
de les dades actuals abans de tornar a desar.

## Autorització atòmica i transaccions

CommunityAccessPolicy centralitza consulta i administració de comunitats.
Les decisions dels casos d'ús segueixen la matriu de l'ADR 0002.

Les altes de finques i invitacions utilitzen INSERT SELECT amb comprovació
d'administració local dins de la mateixa sentència. Les edicions utilitzen
els predicats d'autorització i versió corresponents.

L'acceptació d'invitacions comparteix transacció entre consum del token,
alta de compte i pertinença. La comprovació de caducitat, estat i administració
de l'emissor es repeteix en el consum atòmic. Un rollback permet reintentar
una operació fallida sense deixar un compte o pertinença parcial.

L'aprovisionament inicial utilitza una transacció i un bloqueig assessor
PostgreSQL per serialitzar execucions. L'assignació global repetida és idempotent.

Els futurs processos reintentables defineixen la seva clau d'idempotència,
els efectes coberts i la recuperació abans d'implementar el cas d'ús.
Les operacions econòmiques conserven les seves garanties de consolidació
i traçabilitat definides a PROJECT.md.

## Aïllament de comunitats

Les dades pròpies d'una comunitat inclouen CommunityId. Les relacions entre
aquestes dades incorporen la comunitat a les claus per impedir referències
creuades. Les consultes i escriptures declaren el filtre de comunitat.

La identitat procedeix de la sessió verificada al servidor. Els permisos
del navegador serveixen per presentar la interfície i es tornen a comprovar
al servidor en cada operació.

Les proves cobreixen dues comunitats, lectures, escriptures, permisos
revocats i accessos directes per ID.

## Paginació i consultes

Les llistes de comunitats i finques accepten els paràmetres següents.

| Paràmetre | Regla |
|---|---|
| page | Per defecte 1, entre 1 i 1000000 |
| pageSize | Per defecte 50, entre 1 i 100 |
| search | Opcional, màxim 100 caràcters |

Les consultes filtren a PostgreSQL, projecten DTOs i s'ordenen per nom i ID.
La navegació actual utilitza desplaçament i límit. El cos de resposta és
un array. Una pàgina amb menys elements que pageSize indica el final.
Una pàgina completa pot tenir una pàgina posterior buida.
Angular proporciona navegació anterior i següent.

Els índexs de comunitats cobreixen nom i ID. Els de finques cobreixen
CommunityId, nom i ID. Les millores posteriors s'ajusten a mesures de
consulta i volum real. Si es necessita estabilitat entre pàgines amb
modificacions concurrents o més volum, el contracte evolucionarà a cursor
amb la transició de clients corresponent.

## Límits de dependències i classes base

Les dependències permeses són les de l'ADR 0004.
Les classes base tenen l'abast de l'ADR 0005.

Les proves descobreixen tots els controladors ASP.NET Core i verifiquen
l'herència i les dependències. Les comprovacions d'assemblatge, signatures,
camps i IL detecten referències d'infraestructura fora del punt de composició.

Les interfícies es defineixen segons les capacitats que necessita el consumidor.
La composició permet substituir les implementacions. Cada classe derivada
conserva el contracte de la base i utilitza les operacions protegides
segons les regles del seu cas d'ús.

## Claus compartides i diverses instàncies

Data Protection utilitza PostgreSQL com a repositori de claus amb el nom
d'aplicació ComunitApp. Totes les instàncies comparteixen aquest repositori.

| Configuració | Funció |
|---|---|
| Deployment__ReplicaCount | Nombre previst d'instàncies, per defecte 1 |
| DataProtection__CertificatePath | Certificat PFX amb clau privada per xifrar claus |
| DataProtection__CertificatePassword | Contrasenya del certificat proporcionada com a secret |
| DataProtection__PreviousCertificatePath | Certificat anterior durant la rotació |
| DataProtection__PreviousCertificatePassword | Contrasenya del certificat anterior |

El nombre d'instàncies és com a mínim 1. Un valor superior a 1 exigeix
certificat a l'arrencada. Els certificats actual i anterior han de contenir
clau privada. Configurar el certificat anterior exigeix també l'actual.
El desenvolupament local amb una instància pot utilitzar claus persistides
sense certificat. La configuració de producció proporciona el certificat
i la gestió de secrets corresponents.

La rotació distribueix els certificats antic i nou abans del canvi, activa
el nou per protegir claus i conserva l'antic mentre les dades protegides
vigents el necessitin. La retirada requereix comprovar la lectura entre
instàncies i conservar les claus necessàries amb els backups.
Data Protection gestiona la rotació de les seves claus.

Les migracions s'apliquen abans d'arrencar la versió d'API que les necessita,
en un pas controlat de desplegament.

## Regles dels mòduls futurs

- Imports i coeficients utilitzen decimal amb precisió definida.
- Dates civils utilitzen DateOnly i els instants es representen en UTC.
- Titularitats, coeficients i regles preserven vigència i historial.
- Els repartiments segueixen l'ADR 0003 i la política financera validada
  abans d'implementar els càlculs.
- Fitxers i exportacions comproven identitat, pertinença i permisos en tots
  els camins d'accés.
- Les tasques de negoci en segon pla incorporen coordinació entre instàncies,
  reintents i prevenció de duplicats abans d'habilitar-se.
- L'emmagatzematge de fitxers privats és accessible a les instàncies autoritzades.
- Cada integració externa concreta configura proveïdor, credencials i garanties
  abans d'activar-se.
- La validació operativa de producció es completa en la fase de desplegament.

## Criteris de verificació

1. Les invariants es proven des de construcció i modificació públiques.
2. Els casos d'ús es proven amb ports substituïbles i temps controlable.
3. Els contractes de persistència s'executen amb PostgreSQL real.
4. Dues edicions amb la mateixa versió produeixen un canvi i un conflicte.
5. Les proves de transacció cobreixen rollback, reintent i consum únic.
6. Les proves d'aïllament inclouen dues comunitats i accés directe per ID.
7. La CI executa els tests i les comprovacions de dependències.
8. La paginació valida límits i ordenació determinista.
9. Dos hosts comparteixen cookies amb claus xifrades.
10. La rotació conserva la lectura amb el certificat anterior i després de reiniciar.
11. La migració preserva les dades del model anterior.
12. Els formularis gestionen conflictes i recàrrega en navegador real.

La [matriu de conformitat](../architecture/adr-0006-conformitat.md) relaciona
aquests criteris amb les evidències vigents.
