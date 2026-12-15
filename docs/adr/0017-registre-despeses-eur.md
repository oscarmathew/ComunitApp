# ADR 0017 · Registre EUR i revisió persistent d'extractes

Estat acceptat i implementat. 8 de desembre de 2026.

## Moneda i abast

L'usuari confirma exclusivament EUR i un màxim de dos decimals, sense
arrodonir decimals sobrants. EuroMoney valida text decimal invariant abans de
convertir a decimal; rebutja exponents, agrupacions, signes en despeses manuals,
zero, imports negatius i precisió sobrant. Els imports de despesa són positius,
amb fins a 26 dígits enters i dos decimals. PostgreSQL numeric(28,2), currency
EUR amb restricció de BD. API i UI intercanvien imports com a text; no s'utilitza
Number/float/double ni s'arrodoneix. Es mostren sempre dos decimals a la UI.

El primer registre permet alta i consulta immutables de despeses amb data
civil, concepte i categoria. L'alta no significa pagament ni conciliació.
No hi ha edició/esborrat, assentaments, saldos, repartiments, devolucions,
cancel·lacions ni consolidació en aquest increment. Les rectificacions futures
hauran de conservar la traçabilitat; no s'afegeix un UPDATE econòmic genèric.
L'únic esborrat permès és el d'un extracte totalment pendent i sense dependències
([ADR 0044](0044-eliminacio-extractes-pendents.md)).

BankAccount és ara una referència de compte amb nom únic per comunitat,
moneda EUR i actor/instant d'alta. No emmagatzema IBAN ni saldo, i no executa
operacions bancàries. La configuració de mandats/SEPA continua pendent.

## Ports, autorització i dades

ExpenseService, BankAccountService i StatementImportService hereten BaseLogic.
Consumeixen ports explícits IExpenseRepository, IBankAccountRepository,
IStatementRepository i IBankStatementParser, identitat, política d'accés i
TimeProvider. Validators FluentValidation a Application; invariants a Domain.
Les classes de dades tenen setters privats. El lector CSV no accedeix a BD.
Els repositoris hereten BaseRepository i el controlador hereta BaseController.

Només administració local. No hi ha accés implícit per a globals ni membres;
les lectures i les escriptures SQL tornen a verificar la pertinença local.
FK compostes per a categoria, compte, lot, fila i despesa impedeixen vincles
entre comunitats. CSRF en totes les escriptures, també en preparar un extracte.

L'alta immutable conserva CreatedByUserId/CreatedAt del servidor i origen
Manual/Statement. El GUID de petició d'una alta manual/compte permet reintents:
mateixa clau i mateix contingut retornen el registre anterior, sense nova alta;
clau repetida amb contingut diferent retorna conflicte. Dues despeses iguals
amb peticions diferents continuen essent possibles, perquè poden ser legítimes.

## Preparació i detecció

Carregar un CSV en un compte autoritzat crea únicament StatementBatch i
StatementImportRow. Es confirma explícitament que el fitxer és en EUR; si
s'ha mapat la columna de moneda, valors diferents d'EUR donen error de fila.
El límit HTTP inclou 2 MiB de fitxer i marge per al formulari; el parser torna
a verificar bytes, files i columnes. Mapping JSON i tipus/extensió CSV validats.

No es desa el fitxer original ni el seu nom. Es conserva SHA-256 dels bytes,
empremta de mapping/versionat/EUR/escala, compte, files necessàries per revisar,
actor i instant. Mateix compte, fitxer i mapping reutilitzen el lot existent;
cap fila revisada es reinicia. Una exportació diferent pot crear un nou lot,
però es compara amb registres anteriors abans de confirmar.

La taula indica possibles coincidències. El detall proposa fins a deu despeses
de la comunitat amb el mateix import, prioritzant igual data, i avisa si n'hi
ha més. No són coincidències confirmades: la data/concepte es mostren per revisar.
Una cerca paginada permet triar una despesa diferent de les candidates inicials.
Les files amb data, import, concepte i referència iguals dins del mateix compte
es mostren com a possibles duplicats, incloses les del mateix lot. No es confia
que una referència bancària sigui única ni s'eliminen càrrecs repetits.

Les llistes de files calculen les marques de coincidència amb consultes
agrupades i existència SQL; no fan consultes per cadascuna de les files.
La pàgina i els candidats són limitats, amb lookahead i índexs per tenant/import/data.

## Confirmació atòmica

Pending → Created, Linked o Ignored, una sola vegada. Deixar pendent no fa cap
escriptura de decisió ni desa l'esborrany de formulari. L'actor, instant UTC,
versió i nota de revisió queden registrats. No es modifica una decisió acabada.

- Create requereix fila vàlida, sortida negativa, categoria de la comunitat i
  confirmació expressa de crear-la malgrat coincidències si n'hi ha. Domain
  converteix la sortida en un import positiu; la nova despesa pren data i concepte
  mostrats al detall. La clau de despesa és la de la fila per garantir idempotència.
- Link associa una despesa existent de la mateixa comunitat, sense crear-ne
  una altra ni alterar el seu import. No assumeix igualtat d'imports ni cardinalitat
  1:1 de pagaments: és un vincle revisat, no una conciliació monetària.
- Ignore conserva la fila i la seva decisió; no crea ni esborra despeses.

Les coincidències es tornen a llegir en confirmar. Una coincidència nova sense
reconeixement explícit retorna 409; no hi ha confirmació a partir d'un preview
obsolet. La UI recarrega i requereix revisar novament. Els intents iguals sobre
una fila ja confirmada retornen el resultat anterior; els incompatibles, conflicte.

Les escriptures financeres es serialitzen per comunitat amb advisory lock de
transacció. Les insercions i l'actualització de la revisió comproven autorització
en SQL. Inserir despesa i actualitzar fila/auditoria formen la mateixa transacció;
si falla la revisió, no queda una despesa òrfena. Restriccions de versió/estat i
FK protegeixen la consistència. El rollback de migració es bloqueja si existeix
qualsevol compte, lot o despesa, per evitar destrucció d'historial.

## UI i pendents

Despeses agrupa Registre, Categories, Comptes i Extractes. ZardUI oficial,
formularis separats de les taules, Eye a les files, opcions al darrer th i refresh
al peu. CSV en ordre d'origen; ordenació remota al registre/comptes. Lookup de
categories/comptes/despeses paginat; no es carreguen catàlegs complets.
Angular Router conserva comunitat, vista, lot i fila sense dades bancàries a
la URL. Canviar de comunitat descarta fitxers i respostes pendents. Recarregar
un lot recupera el que està desat, no repeteix cap confirmació.

Els perfils de mapping persistents estan implementats segons ADR 0018.
XLSX està implementat segons ADR 0019. Els ADR 0036 i 0040 cobreixen els
pagaments de despeses i les rectificacions manuals. La revisió de decisions
d’extracte continua pendent. Abans de producció cal completar
retenció de files no confirmades i la resta de requisits RGPD/operació de la
fase de desplegament. Les files són privades; no hi ha fitxers reals als tests,
Git, URLs o logs d'aplicació, ni transmissió a serveis de tercers.

## Evidència

Unit tests de moneda, invariants, auditoria injectada i denegació d'escriptures.
PostgreSQL real: aïllament, reimportació, reintents, càrrecs idèntics legítims,
confirmacions concurrents, rollback després de l'INSERT i protecció de migració.
HTTP: CSRF, permisos, EUR/precisió, preparació sense altes i vinculació expressa.
Angular: decimals sobrants, clau de reintent, prepare/inspect sense despeses,
confirmació de coincidències i neteja de fitxer/context. Chromium recorre el
flux en escriptori/mòbil amb dades fictícies, sense modificar el pilot.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.

## Protecció dels originals a PostgreSQL

La migració `20261213220000_PreserveExpenses` rebutja qualsevol `UPDATE`
o `DELETE` de files d’`Expenses`, tant manuals com procedents d’un extracte.
La protecció també s’aplica a despeses sense pagaments ni altres referències.
Els pagaments, les anul·lacions de pagaments i les rectificacions (ADR 0040)
s’han de registrar per separat i conservar la referència a l’original.
