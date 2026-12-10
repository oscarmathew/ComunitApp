# Conformitat amb l'ADR 0006

Abast de la verificació del 5 de desembre de 2026 sobre les funcionalitats
existents. El desenvolupament funcional queda aturat mentre es valida aquesta
evolució. Les condicions de funcionalitats futures s'aplicaran quan existeixi
el seu cas d'ús i abans d'habilitar-lo.

| Decisió | Implementació i evidència |
|---|---|
| Responsabilitat dels casos d'ús | Serveis d'Application cohesius per funcionalitat, ports específics, controladors HTTP. La separació en handlers individuals es reserva al creixement de responsabilitats previst per l'ADR |
| Invariants de domini | Constructors i modificacions controlades en Community, Property, CommunityMembership i CommunityInvitation. Enum PropertyKind. DomainAndValidationTests prova construcció, mutació i estats previs després d'errors |
| Validació | Validators de FluentValidation per comunitats, finques, accés, invitacions i paginació. Comparteixen les regles pures del domini. Els codis de validació són estables |
| Errors traduïbles | ProblemDetails inclou code i errors de camp. Angular tradueix conflictes i errors de dades coneguts |
| Concurrència optimista | Version a comunitats i finques, predicat atòmic en SQL, HTTP 409 en conflicte. SaveChanges incrementa la versió de les entitats modificades. Contractes proven dues escriptures independents |
| Transaccions | Invitacions i alta inicial mantenen transacció. Les proves reals comproven rollback, reintent i consum concurrent únic |
| Aïllament i permisos | CommunityAccessPolicy centralitza consulta i administració. Claus compostes i SQL amb filtres de tenant. INSERT SELECT comprova administració en altes de finques i invitacions |
| Creixement de consultes | Paginació limitada, filtre search, ordenació nom/ID, projecció DTO i índexs per tenant i ordenació. Contractes comproven pàgines disjuntes i filtre |
| Arquitectura automatitzada | Descobriment de tots els controladors, comprovació d'herència, referències d'assemblatge, signatures, camps i IL fora del punt de composició. Domain i Application tenen dependències permeses explícites |
| Classes base | BaseController per HTTP, BaseLogic per compte actual i BaseRepository per EF. Operacions específiques i ports preservats |
| Instàncies múltiples | Data Protection persisteix a PostgreSQL, xifrat amb certificat configurable. ReplicaCount superior a 1 requereix certificat. Prova amb dos hosts, cookie compartida, reinici i certificat anterior durant rotació |
| Compatibilitat de dades | Prova d'actualització des de la migració Properties conserva finques i assigna Version=1. La conversió d'enum conserva Residential/Commercial a la base |
| Contractes de clients | Arrays de llista preservats, paginació documentada. Version=1 com a transició per clients antics. Angular envia la versió llegida i ofereix recàrrega després de conflicte |

## Verificació de navegador

Chromium amb PostgreSQL i dos fulls del mateix compte verifica edicions
concurrents de comunitats i finques. La segona pantalla rep el conflicte,
mostra el missatge traduït i recupera les dades actuals amb recàrrega.
La persistència es comprova també amb un reinici de pàgina.

## Condicions per a fases futures

- Imports, coeficients i períodes amb regles pròpies incorporaran tipus de domini
  i proves quan s'implementin les funcionalitats corresponents. Les decisions
  financeres i d'arrodoniment continuen subjectes a validació del producte.
- Fitxers, exportacions i tasques incorporaran autorització de comunitat abans
  d'estar disponibles. Actualment aquests fluxos encara són fora del codi.
- Els processos de negoci en segon pla requeriran coordinació, tractament de
  reintents i idempotència abans d'activar-se en diverses instàncies.
- La configuració de producció exigeix distribució dels secrets i certificats,
  còpies de seguretat i pas controlat de migracions. Les proves locals de dos
  hosts acrediten el mecanisme de compartició, i la instal·lació de producció
  requerirà la seva validació operativa.

Aquest document descriu conformitat comprovable per a l'abast actual. Qualsevol
nova funcionalitat ha d'aportar l'evidència corresponent. La verificació té l'abast indicat i s'ha de repetir quan canviïn les regles o els límits arquitectònics.

## Resultats de verificació

La comprovació local completa passa 32 proves unitàries i 22 proves
HTTP, arquitectura i contractes de persistència amb PostgreSQL real, sense
omissions. Angular compila i passa 8 proves. La prova Chromium de conflictes
de comunitats i finques passa amb recàrrega i persistència.

La prova de Data Protection comprova xifrat de claus a PostgreSQL, cookies
entre dos hosts independents, canvi de certificat amb el certificat anterior
disponible i lectura després de reiniciar un host.

La [CI del commit 4ed096d](https://github.com/oscarmathew/ComunitApp/actions/runs/47476679488)
ha completat correctament els jobs de backend i frontend per a l'enduriment inicial.

## Última revisió

La revisió del 5 de desembre de 2026 ha contrastat els ADR amb el codi,
les dependències i la configuració de CI. S'han reforçat les precondicions
de Data Protection per rebutjar ReplicaCount inferior a 1, certificats
sense clau privada i rotació sense certificat actual.

La verificació completa passa 32 proves unitàries, 22 proves HTTP,
arquitectura i persistència amb PostgreSQL real i 8 proves Angular.
El build del frontend també passa. La revisió cobreix les funcionalitats
actuals i conserva les condicions operatives dels mòduls futurs i de producció.

## Aplicació a titularitats

OwnershipService i IOwnershipRepository mantenen els límits de capes. El nou
controlador hereta BaseController i passa les proves generals d'arquitectura.
Ownership encapsula construcció i finalització; les dates es validen a domini
i Application. La finalització comprova versió i permís en SQL, preservant l'alta.
OwnershipRepositoryTests comprova relació molts a molts, FK compostes, autorització,
paginació i carreres de duplicació/finalització amb PostgreSQL. PostgresSessionTests
cobreix CSRF, HTTP, conflictes i exclusió de membres i administradors globals
sense administració local. Vegeu ADR 0009 per a l'exclusió temporal i la traçabilitat.

## Aplicació a rectificacions

ADR 0010 afegeix una substitució transaccional amb auditoria immutable.
OwnershipCorrection té propietats restringides; les proves generals inclouen
la nova entitat. FV valida motiu/dates/versió, i SQL condiciona la mutació a
administració local i versió. Les FK de l'auditoria vinculen la mateixa comunitat
i finca. PostgreSQL cobreix rollback de solapaments, persones alienes, carreres
de rectificació i competència amb finalització; la migració preserva dades i
bloqueja un rollback destructiu. HTTP comprova CSRF i denegació a membres,
comunitats alienes i administració global sense administració local.

## Consulta inversa per persona

El nou port IPersonOwnershipReader limita el consumidor a lectura. Les files es
projecten a DTO amb filtre de comunitat/administració, ordre estable i PageQuery.
Les proves cobreixen filtre per nom, tipus de finca, paginació disjunta, registres
rectificats i denegacions. El client descarta respostes anteriors quan canvia el
context i conserva els formularis d'alta/edició fora de la vista de consulta.

## Configuració del model de coeficients

ADR 0011: servei amb port explícit, domini amb setters privats i validació FV.
Les consultes i la inserció comproven administració local i comunitat; la
versió única per comunitat resol canvis concurrents amb 409. TimeProvider
i identitat s'injecten. Les revisions conserven actor/motiu/instant, i el
rollback es rebutja si hi ha historial. PostgreSQL real cobreix aquestes
garanties i la revocació de permisos; HTTP verifica CSRF i denegacions.
UI ZardUI validada en Chromium a 1440 i 390 px: configuració, historial,
cancel·lació i edició concurrent. 115 proves locals correctes; build de
producció dins del pressupost i model EF sense canvis pendents.

## Valors de coeficient i taules

ADR 0012: domini decimal exacte, port específic, servei amb identitat i temps
injectats, API sense referències d'infraestructura, repositori autoritzat i
condicionat a versions de finca/model. FK compostes, historial append-only,
rollback bloquejat, lock de comunitat compartit amb la configuració de model.
Proves reals cobreixen precisió màxima, zero, aïllament, revocació, versions
concurrents, model obsolet, auditoria, CSRF i denegació a membres/globals.

Les consultes de taula ordenen al servidor abans de paginar, només per camps
permesos, amb ID de desempat. El lookahead és com a màxim una fila addicional
a la mida validada (fins a 100). Els formularis no es barregen amb les llistes.
ZardUI oficial, composicions app-* i preferències persistents verificades.
141 proves locals correctes, build sota pressupost i model EF coherent.

Revisió visual final en Chromium: compacta/confort, ordenació entre pàgines,
última pàgina completa sense navegació a una buida, preferències després de
recarregar i targetes mòbils sense desbordament horitzontal. Coeficients amb
coma i sis decimals, rang percentual, zero explícit, historial i conflicte de
model verificats. Cerca conservada en canviar ordre i mida de pàgina.
Extracció i18n: 374 missatges.

## Revisió conjunta dels coeficients

ADR 0013 incorpora una consulta segregada ICoefficientReviewReader i una
avaluació de domini pura, sense dependències EF/HTTP. Totals numeric exactes,
DTOs de text decimal i comparació sense toleràncies. La transacció de lectura
RepeatableRead manté autorització, revisió de model, totals i files coherents.
Cerca i paginació limiten les files, però no els totals de comunitat. SQL
parametritzat i LINQ amb camps permesos, scope de comunitat i rol local.

157 proves locals correctes. Cobertura de suma de vuit pesos màxims, zero,
pendents, percentatges límit, permisos, revocació, paginació i context Angular.
No hi ha canvis de persistència ni una aprovació financera desada.

## Catàleg de categories de despesa

ADR 0014: domini amb validació i setters privats, servei amb port explícit,
identitat/política/temps injectats i controlador HTTP sense infraestructura.
Repo amb alta/edició autoritzades, versions en SQL i auditories transaccionals.
Resultat DuplicateName separat de Conflict. FK compostes i índexs per tenant.
Els tests PostgreSQL forcen una fallada d'auditoria després de l'UPDATE i
verifiquen rollback de la categoria, a més de dues edicions concurrents,
duplicats, revocació, aïllament i protecció de rollback de migració.
La UI aplica ZardUI i modes excloents, amb errors que conserven el formulari.
166 proves locals correctes, build sota pressupost i model EF coherent.

## Àmbits de navegació i catàleg global

La separació entre catàleg global i Configuració local conserva els permisos
existents. La nova resposta PageWindow és optativa; el selector anterior manté
la llista. Proves PostgreSQL i HTTP cobreixen ordre, lookahead i filtre de
comunitats pròpies per a comptes no globals. La creació segueix protegida al
servidor i no assigna administració local. 168 proves locals correctes.
Les targetes són botons natius amb focus i activació de teclat/tàctil verificats.

## Navegació per URL i consulta de finques (8 de desembre de 2026)

ADR 0015: Angular Router/Location, estat de navegació sense dades de formulari,
restauració amb lectures autoritzades, context i respostes antigues descartats.
Les proves de Router cobreixen historial i entrades directes; shell cobreix
URL de configuració sense administració local. La fitxa de finca no exposa
formulari de coeficient ni fa lectures privilegiades sense administració.
ADR 0013: únic punt UI de configuració a la gestió comunitària; la fitxa és
consulta. 60 proves Angular correctes i fluxos de navegador en mòbil/escriptori.
Contractes, aïllament i permisos del backend no modificats. No hi ha migracions.

## Lector CSV sense efectes econòmics

IBankStatementParser és un port d'Application amb DTOs explícits. L'adaptador
CSV d'Infrastructure només llegeix streams i no referencia repositoris ni EF.
S'ha verificat la separació de capes, la precisió exacta abans de decimal.TryParse,
la conservació de càrrecs idèntics, els límits i la cancel·lació amb proves de
fitxers ficticis. Cap canvi de permisos, migracions o escriptures econòmiques.
La política de moneda es va confirmar posteriorment: EUR/2 decimals (ADR 0017).

## Registre EUR i confirmació d'extractes

ADR 0017: EuroMoney i transicions a Domain, serveis BaseLogic amb ports,
FluentValidation i identitat/temps injectats. Repositoris BaseRepository amb
verificació SQL d'administració local, FK compostes i transaccions. CSV separat
de persistència i sense efectes econòmics. API/BaseController només adapta HTTP.
Imports exactes de text, moneda EUR i precisió verificats abans d'escriure.
Es comproven reintents, doble confirmació, rollback després d'inserir la despesa,
reimportació, aïllament, permisos/CSRF i migració protegida sobre PostgreSQL real.
La UI exigeix decisió expressa, no arrodoneix i preserva context/navegació.

## Perfils d'importació CSV

ADR 0018: CsvStatementLayout immutable a Domain, invariants compartides pel
parser i els perfils; DTOs/validació/port i BaseLogic a Application. Adaptador
EF BaseRepository amb JSONB intern, FK composta al compte i índexs de consulta.
Transacció/idempotència amb autorització final a SQL, identitat i temps injectats.
Controlador BaseController sense dependència d'Infrastructure. Component Angular
específic per perfils, amb controls ZardUI i descart de respostes d'un altre context.

## Lector Excel

ADR 0019: port/DTOs a Application, lector OOXML i normalitzador compartit amb CSV
a Infrastructure. El controlador adapta HTTP, sense XML/ZIP/EF. Identitat i
compte verificats abans de llegir; validació monetària EUR/2 i autorització
final de persistència preservades. Lectura limitada/cancel·lable, sense cap
resolució externa ni execució de fórmules. Selecció de full explícita; inspecció
sense escriptures i reimportació idempotent diferenciada per format/full.

## Consulta i CSV de despeses

ADR 0020: servei BaseLogic i ports de lectura/CSV a Application, adaptadors
BaseRepository i format de fitxer a Infrastructure; controlador BaseController.
Sense escriptures ni modificacions de Domain. Revalidació de rol local i
CommunityId, filtres comuns i instantània RepeatableRead per total/files.
SUM numeric convertit a text al servidor i import textual a Angular/CSV.
Exportació acotada sense truncament, contingut segur per a fulls de càlcul,
no-store i descarte de descàrregues d'un context anterior.

## Usuaris comunitaris vinculats

ADR 0021: PersonId obligatori a CommunityMembership, FK tenant/persona i índex
únic; Identity global independent. Serveis/ports/validació a Application,
repositori BaseRepository i controladors BaseController. Estat actiu filtrat
a EF i condició explícita a autoritzacions de SQL directe. Els endpoints de
gestió inclouen desactivats amb comprovació explícita de l'actor actiu.
Transacció i bloqueig per comunitat, versions i auditoria immutable; cap
reassignació d'identitats. Migració guardada sense inferir persones i Down
protegit. UI oficial ZardUI, rutes sense secrets i descart de respostes antigues.


Nomenaments d’administradors de comunitat: cas d’ús i port global separats,
rol global verificat a Application i a BD, controlador derivat de BaseController,
repositori BaseRepository. Bloqueig/versió/motiu/auditoria transaccionals sense
atorgar accés local implícit al global. Els administradors locals no poden
modificar rols ni desactivar administradors.


ADR 0022: mòdul Governance amb BoardService/IBoardRepository, BoardRepository
(BaseRepository) i BoardController (BaseController). Regles a Domain,
validació/DTOs/ports a Application, metadades/càrrecs atòmics i aïllament compost.
Versions, lock per comunitat, guard SQL d’actor actiu i historial immutable amb
triggers diferits per president. No concedeix cap rol tècnic pel càrrec de junta.

## Revisió del 9 de desembre

Els ADR 0023/0024 incorporen arxiu auditat i administració global de totes les
comunitats. La funció comunitapp_can_administer manté la comprovació a la BD
en consultes LINQ i escriptures SQL. No es creen pertinences globals sintètiques.
Arxiu, titularitats, invitacions, accessos i juntes comparteixen serialització
per comunitat; les persones arxivades es rebutgen com a candidats nous.

La cerca accent-insensible es manté a Infrastructure (unaccent), amb pàgines
acotades i cerca literal. Domain no depèn de PostgreSQL ni de mecanismes de UI.
ArchiveAudit s’inclou a la prova arquitectònica de setters privats. La migració
additiva PreserveArchiveHistory protegeix auditoria i rollback sense modificar
migracions ja publicades. Les respostes de contextos antics no governen la UI.


## Revisió del 10 de desembre · regles de repartiment

ADR 0025: AllocationCalculator al domini amb cèntims i BigInteger, servei/DTOs/
validació/port a Application, AllocationRuleRepository i controlador base.
Permís i versió a SQL, lock de comunitat, FK compostes i transacció per revisió
amb participants. Historial immutable amb migració additiva i rollback protegit.
Previsualització RepeatableRead; exclusió auditada amb desempat de versió.
Proves amb PostgreSQL de permisos locals/globals, revocació, aïllament, concurrència,
canvi de model, arxiu i intents d'alteració de l'historial. La UI reutilitza els
components oficials i els controls de taula comuns. No consolida imports.
