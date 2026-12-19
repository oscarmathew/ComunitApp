# Continuïtat del desenvolupament

Prioritat actual: [portal en proves a mitjan gener de 2027 i producció preparada a finals de gener](PILOT-GENER.md), amb cost contingut.
Els traspassos entre comptes propis estan inclosos per al compte de reserva.
El següent increment econòmic és concretar-ne les decisions financeres i
implementar-los. Preparar també el desplegament local reproduïble amb dades
fictícies. Les altres ampliacions ajornables es reprenen a partir del febrer.
La remesa real continua prevista com a molt aviat per al febrer de 2027.

El laboratori local ja està implementat i assajat, incloent-hi la
restauració de la base i claus, cookie anterior i perfil SEPA protegit.
Vegeu [guia i resultats](DESPLEGAMENT-LOCAL.md) i [ADR 0056](adr/0056-preparacio-desplegament-i-rag.md).
Coolify es manté com a opció de desplegament. El LLM amb RAG continua futur,
sense serveis d'inferència ni emmagatzematge vectorial contractats.
La [proposta concreta de traspassos](TRASPASSOS-NEXT.md) requereix confirmar
les regles financeres pendents abans d'implementar-ne els efectes.
Readiness ara exigeix també les migracions aplicades. Han passat 21 proves
.NET dirigides i 6 Python. La darrera arrencada completa està limitada pel
disc de 8 GB amb Docker vfs del Cloud; en reprendre'l no hi ha socket
Docker gestionat. Vegeu el registre de la guia abans de repetir l'assaig.

Consulteu l’[auditoria global](AUDITORIA-ARQUITECTURA.md). Per a economia, continueu amb [P1.3](ECONOMIA-NEXT.md), amb els altres ingressos implementats i els traspassos encara pendents. Per a SEPA, la descàrrega contrasta els titulars reconstruïts amb l’XML. Consulteu la [guia de lots](SEPA-NEXT.md) i la proposta de [lectura bancària](adr/0054-sincronitzacio-bancaria-lectura.md).

## Context històric del 4 de desembre de 2026

## Punt d'entrada

Llegiu AGENTS.md, PROJECT.md, ROADMAP.md i els ADR abans de modificar el projecte.
La fase 0 està aprovada. La fase activa en aquella data era la 1. Weblate queda per a més endavant.

## Estat verificat

El repositori remot és https://github.com/oscarmathew/ComunitApp, branca main.
El commit inicial és bf143b7. La primera CI de GitHub ha superat els passos de
build i tests de frontend i backend amb PostgreSQL.

Hi ha Identity, cookies Secure, CSRF, límit d'intents, llista de comunitats,
administració global i local, invitacions d'un sol ús i alta local del primer
administrador. Angular té formularis d'accés i invitacions i preferències amb Signals.
Les migracions estan versionades. El README descriu l'arrencada HTTPS.

MFA TOTP (ADR 0031): login en dos passos (`/api/session/two-factor`), codis de
recuperació d'un sol ús, panell de seguretat a Angular. Obligatori per a administradors
globals fora de Development (`Security:RequireGlobalAdministratorTwoFactor`); fins que
l'activen reben 403 `twoFactor.setupRequired` fora de `/api/session`. Sense migració.

## Decisions del producte

- L'alta ordinària és per invitació.
- Diversos administradors globals poden veure totes les comunitats.
- Cada comunitat pot tenir diversos administradors locals.
- Els administradors globals administren de facto totes les comunitats, sense persona ni pertinença local (ADR 0024).
- Les invitacions creen membres. Només els globals nomenen administradors locals des de la UI global;
  l'ordre local queda per a l'aprovisionament d'operador.
- PWA, Capacitor i Weblate queden per a fases posteriors.

## Treball pendent de la fase 1

1. Flux d'invitacions validat en Chromium el 4 de desembre de 2026:
   dos contextos independents, creació per administrador local, acceptació en
   vista mòbil de 390 × 844, accés del convidat a la comunitat, absència del
   formulari d'administració per al membre i rebuig de reutilització del codi.
   No s'ha detectat desbordament horitzontal en aquesta vista.
2. La correcció de FormGroup resol l'enviament del formulari de creació.
   La prova de regressió del frontend també passa.
3. Preparar lliurament de correus, confirmació i recuperació de comptes.
   Proveïdor i configuració externa pendents. No enviar correus sense autorització.
4. CRUD de comunitats, finques, persones, titularitats, coeficients i càrrecs.
   Finques, persones i titularitats ja existeixen amb arxiu auditat. L'aïllament per ID i escriptures
   es prova a CommunityIsolationHttpTests i PostgresSessionTests.
5. Configuració pilot completada amb scripts/seed-pilot.ps1: 8 finques, 10 veïns i 11 titularitats fictícies.
   (via API, idempotent per nom de comunitat, 10 veïns i 11 titularitats incloent cotitularitat i històric).
6. Auditoria de canvis de permisos i gestió operativa d'administradors.

## Entorn i proves

La CI proveeix PostgreSQL i activa les proves d'integració amb
COMUNITAPP_TEST_POSTGRES. Localment cal una base dedicada de proves.
Les eines instal·lades sota /tmp i els processos dels torns anteriors són temporals.
Cal comprovar-los abans de reutilitzar-los. No dependre dels certificats, comptes
de prova, ports o bases de dades temporals d'una sessió anterior.

Les proves de navegador anteriors d'accés, recàrrega i sortida van passar.
El proxy local apunta a HTTPS perquè CSRF requereix una connexió segura.
La previsualització estàtica necessita un proxy d'API per utilitzar autenticació.

Abans de donar la fase 1 per tancada, verificar tots els punts del ROADMAP.

## Consulta de comunitats per identificador

L'API exposa GET /api/communities/{communityId} amb DTO de dades generals.
Comprova la pertinença a la base de dades o el rol global. Retorna 404 tant
per comunitats inaccessibles com inexistents. Les proves cobreixen accés
propi, accés creuat denegat i consulta global. L'usuari ha confirmat creació per globals i edició per administradors locals.
POST i PUT implementats. Angular inclou formularis de creació i edició amb proves de POST/PUT i refresc del selector. La capacitat global es consulta a GET /api/session/capabilities. Validats en Chromium el 4 de desembre de 2026: creació, selecció automàtica de la comunitat nova, edició d'una comunitat amb administració local, persistència després de recarregar i rebuig d'una zona horària invàlida sense alterar les dades desades.

## Finques

Hi ha entitat Property amb clau composta CommunityId/Id i relació restringida
amb Community. Tipus inicials Residential i Commercial. API de llista, consulta
per ID, alta i edició. Es reutilitza el criteri d'administració local per escriure,
i el criteri de consulta de comunitats per llegir. Angular mostra la llista i
formularis d'alta i edició. Pendent validar en navegador aquests nous formularis.

L'usuari ha aclarit que els repartiments poden ser per coeficient o a parts
iguals. Les finques no exigeixen coeficient. La fase econòmica definirà regles
amb vigència i participants elegibles.

## Separació del backend

Prioritat de l'usuari del 5 de desembre de 2026: completar la separació abans
d'afegir funcionalitats. Vegeu ADR 0004. Els casos d'ús són a Application,
els ports s'implementen a Infrastructure i els endpoints són adaptadors HTTP.
Application.Tests referencia Application i prova casos d'ús amb NSubstitute,
sense ASP.NET ni PostgreSQL. Api.Tests conserva la cobertura HTTP i PostgreSQL.
L'aprovisionament local també delega a Application. No hi ha canvis d'esquema
en aquesta refactorització.

Verificació local de la refactorització: 22 proves unitàries i 8 proves HTTP/arquitectura, totes correctes, amb PostgreSQL real i cap prova omesa.

## Classes base

ADR 0005 introdueix BaseController, BaseLogic i BaseRepository<TEntity>.
Les rutes de negoci ara es registren amb AddControllers/MapControllers.
Els quatre controladors hereten de BaseController. Els serveis i repositoris
concrets reutilitzen les bases a les capes corresponents, amb els permisos
i filtres de tenant explícits. Verificació local: 22 proves unitàries i
8 HTTP/arquitectura correctes amb PostgreSQL real i cap prova omesa.

## Evolució arquitectònica pendent

Llegiu ADR 0006 abans de continuar. Documenta casos d'ús, invariants, FluentValidation, errors estables, concurrència, transaccions, aïllament, paginació, proves d'arquitectura i preparació per a diverses instàncies. És una decisió de direcció arquitectònica amb implementació pendent.

## Compliment de l'ADR 0006 sobre el codi actual

Les mancances identificades s'han tractat. Llegiu
docs/architecture/adr-0006-conformitat.md per veure implementació i proves.
S'han afegit invariants de domini, enum PropertyKind, validators,
versions d'edició, conflictes HTTP 409, paginació limitada i permisos atòmics
en INSERT SELECT. La migració ArchitectureHardening preserva dades anteriors.
Data Protection comparteix claus amb PostgreSQL i xifrat amb certificat configurable.
ReplicaCount superior a 1 exigeix certificat. Consulteu README per a migració,
paginació, clients antics i rotació de certificats.

Les tasques en segon pla i els tipus econòmics s'implementaran amb les seves
garanties abans d'habilitar aquelles funcionalitats. La validació operativa
de producció correspon a la fase de desplegament. El treball funcional roman
subjecte a la validació de l'usuari després d'aquest tancament arquitectònic.

## Revisió final abans de reprendre funcionalitats

El 5 de desembre de 2026 s'ha fet la revisió final dels ADR contra el codi.
S'han afegit precondicions de Data Protection i cinc proves de configuració.
El resultat local és de 62 proves correctes, amb PostgreSQL real.
L'usuari ha autoritzat reprendre el treball funcional després d'aquesta revisió.
La fase activa continua essent la 1. Les condicions de producció i mòduls futurs
es mantenen a la matriu de conformitat.

## Increment funcional de persones

PersonService, IPersonRepository, PersonRepository i PersonController implementen
llista, consulta, alta i edició de fitxes per comunitat. Hi ha formularis Angular.
S'apliquen permisos d'administració local fins i tot a les consultes.
Les titularitats i el vincle amb comptes continuen pendents. Vegeu ADR 0007
i l'abast del portal confirmat a PROJECT.md.

## Requisits d'operativa confirmats

L'usuari demana incidències de tipus tiquet i una agenda de professionals
amb contacte preferit. Recollit a PROJECT.md i a la fase 4 del ROADMAP.
El portal permetrà reportar i seguir les incidències autoritzades.
La cardinalitat de preferits i la selecció per especialitat es concretaran
en preparar el flux. Aquest mòdul continua pendent d'implementació.

## UI refeta amb ZardUI

L'usuari ha aturat l'ampliació funcional per corregir la integració parcial.
Totes les pantalles existents s'han refet amb components oficials i un tema
neutral complet. ADR 0008 fixa les regles, AGENTS.md les reforça i
`frontend/src/app/shared/ZARDUI.md` documenta font, commit i compatibilitat.
No confondre el repositori upstream Angular 22 amb l'stack local Angular 21:
només s'han incorporat components seleccionats compilats i provats aquí.

Les plantilles de cada funcionalitat són fitxers HTML separats. El shell ofereix
vistes per secció, conserva el selector i les capacitats del servidor. Els
formularis en línia no necessiten overlays. El selector usa native-select oficial.
S'han afegit cerques de servidor i controls de respostes obsoletes; es descarten
codis privats d'invitació en canviar de comunitat, incloent respostes tardanes.

Verificació d'aquesta revisió: build de producció, 14 proves Angular,
142 missatges i18n i recorregut Chromium amb PostgreSQL dels fluxos existents,
permisos i mòbil (390 px), sense overflow de pàgina. No s'ha modificat el backend.
La UI refeta queda disponible a la previsualització privada de Cloud al port 3000.
L'operativa de producció, els mòduls futurs i el portal continuen pendents.

Els editors tenen modes excloents. A Comunitats, la fitxa de consulta ofereix
accions explícites de crear/editar; no es munten tots dos formularis alhora.
Finques i Persones comencen en llista, obren l'alta amb Afegeix i tanquen
l'editor després de desar/cancel·lar. La recàrrega de comunitat és un esdeveniment
separat del desat. Build i 17 proves Angular correctes.

## Titularitats · primer increment funcional

Implementats Ownership, ports i servei Application, repositori PostgreSQL,
controlador i UI des de Finques → Titularitats. Una persona pot tenir diverses
finques i una finca diversos titulars. Noms i correus no creen comptes ni donen
permisos. Els actors es deriven del compte autenticat, mai de l'entrada HTTP.

Hi ha alta de període i finalització una sola vegada, amb dates civils i final
inclòs, versió, actor i instant UTC. La finalització conserva l'alta. No hi ha
esborrat, reobertura ni modificació destructiva de l'històric. Les rectificacions
requereixen un flux posterior traçable. Percentatges, drets jurídics i efectes
econòmics continuen pendents de concretar.

La migració OwnershipHistory utilitza btree_gist a public i una exclusió GiST
SQL sobre comunitat/finca/persona i daterange inclusiu. Vegeu ADR 0009 i README
per a permisos de migració. El model EF no inclou l'exclusió nativa: es manté
amb SQL versionat. Les claus foranes compostes impedeixen referències creuades.

La vista Angular es carrega amb defer; els tests que importen Properties han
de fer compileComponents abans de crear el fixture. CivilDatePipe preserva el
dia amb Intl i UTC. La UI reutilitza components oficials ZardUI, amb targetes
mòbils, cerca/paginació de persones i modes de consulta/alta/finalització separats.

Verificació local: 39 unitàries, 26 API/arquitectura/PostgreSQL, 23 Angular,
build de producció i model EF sense canvis pendents. Recorregut Chromium amb
copropietat, diverses finques, duplicats, finalització i historial, també amb
zona horària de navegador diferent. La previsualització privada segueix al port 3000.
La revisió visual final usa targetes mòbils amb accions visibles, evita la
necessitat de desplaçament horitzontal i confirma formularis excloents.
Extracció i18n completada: 201 missatges. Total local: 88 proves correctes.

## Alta de titularitats ja finalitzades

OwnershipInput incorpora ValidTo opcional, compatible amb clients que l'ometen.
OwnershipService construeix i finalitza l'entitat abans de persistir-la quan
s'indica aquest límit. El compte i instant d'auditoria provenen de la sessió i
TimeProvider; no representen la data històrica de transmissió. Tot el període
i la seva traçabilitat s'insereixen atòmicament amb el repositori existent.

La UI d'alta admet la data final opcional, envia null si és buida i bloqueja
intervals invàlids. El formulari de finalització continua sent separat.
Es pot afegir un període antic tancat després del vigent sense modificar-lo.
No s'han alterat permisos ni esquema; l'exclusió GiST manté les garanties.
Proves locals: 40 unitàries, 26 API/arquitectura/PostgreSQL, 25 Angular;
build i recorregut en navegador d'escriptori i mòbil correctes.
Les rectificacions de períodes existents continuen pendents.

## Rectificacions implementades

L'usuari ha aprovat el flux de rectificació amb motiu obligatori, conservació
de dades originals, actor/instant i controls de versions i solapaments.
OwnershipService.CorrectAsync crea un substitut; el repositori marca l'original,
insereix el substitut i l'auditoria en una sola transacció. Les fallades
reverteixen tot. OwnershipCorrection és immutable, amb instantànies dels noms
i de la data final inicial del substitut. L'original conserva persona, dates
i auditoria; només canvien IsSuperseded i Version.

La migració OwnershipCorrections afegeix auditoria i FK compostes per finca,
i transforma l'exclusió en parcial: WHERE NOT IsSuperseded. No incloure originals
rectificats en futures consultes de titularitat efectiva ni càlculs. Els clients
anteriors s'han d'actualitzar juntament amb l'API. Rollback bloquejat si hi ha
rectificacions per preservar dades. ADR 0010, README i matriu de conformitat
recullen els contractes.

La UI incorpora Rectifica i Historial de rectificacions en modes excloents.
Mostra motiu, autor, instant en zona de comunitat i dades anteriors/rectificades.
El selector preemplenat reté la persona original encara que no sigui a la pàgina
actual. Dates/selector i cancel·lació segueixen ZardUI. Zona no reconeguda pel
navegador: fallback explícit UTC, provat.

Proves locals: 45 unitàries, 30 API/arquitectura/PostgreSQL, 28 Angular (103).
Cobertura de rollback, dues correccions concurrents i finalització contra
rectificació, migració amb dades anteriors i permisos. Build, model EF i
recorregut real Chromium d'escriptori/mòbil correctes. La fase activa en aquella data era la 1.

## Consulta inversa de titularitats per persona

Implementats PersonOwnershipService i IPersonOwnershipReader, amb DTO explícit
PersonOwnershipDetails. OwnershipRepository implementa aquest port de lectura
separat d'IOwnershipRepository. La consulta verifica comunitat i administració
local; la persona pare es verifica amb IPersonRepository. API a
GET /api/communities/{communityId}/people/{personId}/ownerships, amb PageQuery.

Persones → Finques mostra tots els períodes, amb marca explícita de rectificats,
habitatges/locals, cerca i paginació. Vista de consulta separada, ZardUI, targetes
mòbils i càrrega defer. Els tests de People compilen el component abans del fixture.
No hi ha migració nova ni canvis de permisos. ADR 0007 actualitzat.

Validació: 47 unitàries, 30 API/arquitectura/PostgreSQL, 31 Angular (108), build
i recorregut real en escriptori/mòbil.

## Model de coeficients per comunitat

Criteri aprovat: Percentage per defecte, configurable a RelativeWeight.
Implementats CoefficientPolicyRevision, CoefficientPolicyService i port de
repositori, API GET/PUT coefficient-policy i GET history dins de comunitat.
Versions append-only immediates amb motiu, actor i instant UTC. Només administració
local. Inserció SQL autoritzada i condicionada a versió; índex únic resol curses.
Primera configuració pot confirmar Percentage; després es rebutgen no-op.
Rollback de migració bloquejat quan hi ha revisions. Vegeu ADR 0011.

Comunitats → Model de coeficients: consulta, edició i historial separats amb
ZardUI. No s'han implementat valors per finca ni càlculs. Següent increment:
valors decimals amb històric i validació abans d'ús. Després, regles de despesa
(coeficients/parts iguals, participants/exempcions explícits i vigència).
No deduir exempcions automàtiques pel tipus de finca. Les futures consolidacions
han de conservar snapshots de model/revisió/valors/regles.

Proves locals: 50 unitàries, 31 API/arquitectura/PostgreSQL, 34 Angular (115).

Verificació del model: 115 proves correctes, build de producció dins del
pressupost, model EF sense canvis pendents i extracció i18n (305 missatges).
Chromium confirma configuració inicial, canvi, historial i conflicte entre
pestanyes; vista d'escriptori i mòbil sense desbordament horitzontal.

## Valors per finca i UI de gestió

Criteri confirmat per l'usuari: màxim sis decimals, rebutjar decimals sobrants
sense arrodonir, zero explícit diferent de pendent; percentatges 0..100 i
pesos no negatius. Implementats PropertyCoefficientRevision, servei i port,
repositori i controlador. Ruta /api/communities/{communityId}/properties/{propertyId}/coefficient
(GET/PUT) i /history. Abans dels valors cal un model explícit, versió >0.

Cada valor referencia una revisió de model amb FK composta per comunitat.
Canviar el model deixa el valor actual pendent; l'historial no canvia. Versions
consecutives per finca entre models, motiu/actor/instant, serialització amb
lock de comunitat per evitar curses entre canvi de model i valors. La migració
PropertyCoefficients preserva dades i bloqueja rollback si hi ha valors.
Numeric(28,6); DTOs decimals com a text invariant per evitar Number en Angular.

L'usuari també demana taules ZardUI amb densitat, paginació i ordenació, i una
UI més professional, intuïtiva i ordenada. Les quatre taules existents utilitzen
ListControls/TablePager i TableView, amb UiPreferencesStore per densitat/mida.
Table i Pagination oficials v1.9.0, imports relatius i compact py-1 documentat.
PageQuery incorpora SortBy/Descending/IncludeNext; validació per cas d'ús,
ordre LINQ tipat i ID estable abans de Skip/Take. window=true retorna PageWindow,
sense alterar la resposta de llista anterior. No hi ha total fictici ni última
pàgina si no es coneix. Targetes mòbils, accions agrupades i càrrega defer.

Proves locals 65 + 33 + 43 =141. Build inicial ~471 kB; migració aplicada
a la base de previsualització i model EF sense canvis pendents. Dades de prova
en comunitat explícitament fictícia, sense modificar dades que ha introduït
l'usuari. Següent treball: validació agregada abans d'habilitar repartiments,
regles de despesa amb participants/exempcions i vigència; arrodoniment pendent.

Revisió visual final en Chromium: compacta/confort, ordenació entre pàgines,
última pàgina completa sense navegació a una buida, preferències després de
recarregar i targetes mòbils sense desbordament horitzontal. Coeficients amb
coma i sis decimals, rang percentual, zero explícit, historial i conflicte de
model verificats. Cerca conservada en canviar ordre i mida de pàgina.
Extracció i18n: 374 missatges.

## Correcció de presentació de Persones i Finques

L’usuari demana explícitament taules per a Persones i Finques. Eliminades les
targetes alternatives en mòbil. Les taules ZardUI es mostren en totes les
amplades, amb scroll horitzontal local accessible i accions sense trencaments.
Es conserven densitat, cerca, ordenació, paginació i formularis separats.
Aquest criteri substitueix la decisió anterior de targetes mòbils per a aquestes
dues llistes. No altera les dades, els permisos ni la presentació de titularitats.

Verificat amb Chromium a 390/768/1440 px: taules visibles, scroll local,
accions d’edició i cancel·lació operatives i cap desbordament de la pàgina.
Build de producció i 43 proves Angular correctes.

## Revisió conjunta dels coeficients · 7 de desembre de 2026

Configuració de comunitat → Gestió de coeficients mostra model/revisió, total de tota la comunitat
i finques pendents. Taula ZardUI en totes les amplades amb cerca, filtre de
pendents, ordenació, densitat i paginació. Configura obre la finca en vista
separada i tornar actualitza la revisió. No es generen repartiments.

Coeficients complets: model explícit, almenys una finca, cap valor pendent,
percentatges amb total exacte 100 o pesos amb suma positiva. Zero és informat.
Els filtres i la pàgina només afecten les files, no els totals de comunitat.
Port de lectura ICoefficientReviewReader, transacció RepeatableRead i comprovació
d'administració local. SUM numeric materialitzat com a text; avaluació exacta
en milionèsimes enteres (BigInteger), sense perdre decimals en sumar pesos grans.
Vegeu ADR 0013. La consulta és informativa i no equival a validació financera.

Següent pas: definir regles de despesa amb vigència, participants i exempcions,
abans d'habilitar repartiments, arrodoniment monetari i consolidacions.
La fase activa continua essent la 1.

Verificació: 76 unitàries, 34 API/arquitectura/PostgreSQL i 47 Angular (157).
Build de producció sota 500 kB inicials; no hi ha canvis de model EF ni migració.
Chromium confirma 100% exacte, 99.999999% invàlid, totals globals en filtrar i
paginar, suma de pesos grans, transició de pendent a zero informat, retorn
des de l’edició i canvi de comunitat. Taula visible a 390/768/1440 px, sense
desbordament de la pàgina ni errors JavaScript. Dades de prova només fictícies.

## Catàleg de categories de despesa · 7 de desembre de 2026

Implementada la secció Despeses amb alta, edició i historial de categories.
Nom únic per comunitat (sense distingir majúscules), descripció opcional,
versions i motiu/actor/instant en cada alta/edició. IExpenseCategoryRepository
i ExpenseCategoryService, amb classes base i separació de capes existents.

ExpenseCategories i ExpenseCategoryRevisions amb FK composta, índexs i
escriptures autoritzades. Categoria i auditoria es desen en una transacció;
un error d'auditoria desfà el canvi. Duplicat de nom: 400 amb error explícit;
versió obsoleta: 409. Rollback de migració bloquejat quan hi ha historial.
API /api/communities/{communityId}/expense-categories, GET/POST i GET/PUT
per ID, GET /{id}/history. Només administració local i CSRF en escriptures.

Taula ZardUI en mòbil i escriptori, cerca/ordre remot, densitat i paginació
compartides. Llista, alta, edició i historial en modes excloents. No es mostra
el formulari d'alta després d'editar o cancel·lar. La UI reté entrades en error
i descarta respostes d'una comunitat anterior. ADR 0014.

Aquest catàleg és la base de les futures regles de despesa. Encara no hi ha
imports, participants/exempcions ni càlculs. No dona per acabats els pendents
d'identitat/correu i càrrecs de la fase 1, ni la fase econòmica del full de ruta.

Verificació del catàleg: 79 proves unitàries, 35 API/arquitectura/PostgreSQL
i 52 Angular (166), build de producció de 480 kB aproximats, model EF coherent
i extracció i18n (462 missatges). Migració aplicada a previsualització.
Chromium comprova alta, edició/cancel·lació separades, nom duplicat, conflicte
entre pestanyes amb dades retingudes, historial intacte i paginació de l'historial.
Cerca i ordenació remotes i taula a 390/768/1440 px, sense desbordament de
pàgina ni errors JavaScript. Les dades de prova són explícitament fictícies.

## Inici i àmbits de navegació · 7 de desembre de 2026

A petició de l'usuari, les targetes de l'inici ja no tenen peu «Obre la secció».
Tota la targeta és clicable, canvia al color accent i mostra una fletxa en hover
o focus visible. Botó natiu amb accés per teclat i respecte a moviment reduït.

Comunitats és ara un catàleg d'administració global, fora del menú i les
targetes locals. Configuració agrupa les dades i model de coeficients de la
comunitat activa, només per a administració local. La creació de comunitats
queda al catàleg global i no concedeix rol local ni selecciona el context nou.
Obre és l'acció explícita per entrar a una comunitat. Cap canvi de permisos.

GlobalCommunities reutilitza la taula ZardUI i els controls de llista.
GET session/communities manté el contracte de llista i admet window=true,
sortBy=name i descending, amb lookahead i aïllament preservat. No hi ha migració.
Les instruccions sobre coeficients apunten ara a Configuració → Model de coeficients.

Verificació d'aquests canvis: 79 proves unitàries, 35 API/PostgreSQL/arquitectura
i 54 Angular (168), build inicial de 484 kB i extracció i18n (485 missatges).
Chromium comprova color/fletxa en hover i focus visible, activació amb Espai,
tap tàctil, absència del peu i de Comunitats a l'inici local, catàleg global,
creació/cancel·lació globals i entrada explícita al context. Configuració local
sense alta de comunitats. Cap dada modificada en el recorregut visual.

## Patró compacte de les taules · 7 de desembre de 2026

A petició de l'usuari, s'elimina el bloc redundant «Relació de finques» i
s'estén el patró a les llistes de gestió: acció principal a la capçalera,
opcions al menú de tres punts de l'extrem dret i refresh amb icona al peu.
Cerca visible; ordre/densitat dins del Popover oficial ZardUI. Paginació i
preferències es conserven. La gestió de coeficients queda disponible a Configuració de comunitat. Les titularitats i la consulta de finques per persona també són
taules en totes les amplades. No es modifiquen permisos ni regles de negoci.

Popover i id.directive oficials de ZardUI v1.9.0, amb imports relatius i listener
click natiu equivalent a click.stop, documentat a ZARDUI.md. CDK 21.2.14 amb
compatibilitat Angular 21 comprovada; overlay CSS i gestió de focus accessibles.
El peu de titularitats utilitza un únic paginador comú fora de les files.

Verificació del patró compacte: 54 proves Angular correctes, build de producció
amb bundle inicial de 498,82 kB i extracció i18n (459 missatges). Chromium valida
les set llistes, ordre remot, persistència de densitat, refresh únic al peu,
obertura per teclat, focus/Escape, tancament explícit i toc exterior. Revisió
visual en escriptori i mòbil: menú dins del viewport i sense desbordament de
pàgina; les taules amples conserven el desplaçament horitzontal local.
Canvi exclusivament de frontend i documentació, sense migracions.

## Accés a configuració i accions amb icones · 7 de desembre de 2026

A petició de l'usuari, l'engranatge al costat del títol de les seccions locals
obre la configuració de la comunitat activa, amb els permisos locals existents.
No es mostra al catàleg global ni a la mateixa configuració. Les accions de
les files de totes les llistes passen a icones Lucide amb nom accessible i
title. Les accions primàries d'alta conserven text. Els tres punts verticals
es mouen de la barra superior a l'extrem dret de la capçalera de la taula;
el refresh es manté al peu. La capçalera es conserva durant les recàrregues
per mantenir menú i focus. Sense canvis de backend, permisos ni migracions.

Validació: 54 proves Angular correctes, extracció i18n (470 missatges) i build
de producció correcte. Bundle inicial 502,29 kB: advertiment de 2,29 kB sobre
el llindar orientatiu de 500 kB, sense canviar els pressupostos configurats.
Chromium comprova accés a la configuració de la comunitat seleccionada,
accions de fila amb icones i noms accessibles, menú a la darrera cel·la de
capçalera de les set llistes, sorting remot, densitat persistent, refresh,
focus/Escape i toc exterior. Revisió visual en mòbil i escriptori, sense
desbordament de pàgina. Les proves de shell verifiquen que els membres sense
administració local no disposen de l'engranatge.

## Historial del navegador i fitxa de finca · 8 de desembre de 2026

Correcció del botó enrere natiu amb Angular Router (ADR 0015): secció,
comunitat, detall i panell a la URL. Enrere/endavant i recàrrega recuperen
les vistes; Torna/Cancel·la reutilitzen l'entrada pare i disposen de fallback
per a entrades directes. Les dades es rellegeixen al servidor i les URLs no
concedeixen permisos ni contenen dades de formulari. Cap navegació desa canvis.

Criteri explícit de l'usuari: configuració de coeficients únicament a
Configuració de la comunitat → Gestió de coeficients (ADR 0013 actualitzat).
La fila de Finques només té Visualitza. La fitxa mostra dades generals,
coeficient de només lectura (model inclòs) i titularitats. Accions separades
per dades generals i gestió de titularitats. Incidències i pagaments resten
pendents dels seus mòduls; no es mostren estats ficticis ni s'implementen ara.
Permisos i endpoints del backend preservats; sense migracions.

### Operativa de la previsualització d'aquest entorn

Des del 8 de desembre, web/API/PostgreSQL són contenidors amb restart
unless-stopped, al socket rootless unix:///run/codex-docker/docker.sock.
Noms: comunitapp-preview-web, comunitapp-preview-api, comunitapp-postgres-1.
La BD de prova preservada és comunitapp_browser_b7459a87a7; no reinicialitzar-la
ni tornar a sembrar dades. Les proves visuals usen comunitats fictícies i no
modifiquen les dades de la comunitat pilot.

La web Nginx serveix el build de frontend al port 3000 i fa proxy HTTPS a
l'API. El muntatge readonly apunta al directori frontend estable perquè
reconstruir dist no deixi una versió antiga del directori muntada. Configuració
local: /tmp/comunitapp-preview-nginx-main.conf. API al port local 5301; certificats
locals a /tmp/comunitapp-test.crt i .key. És una configuració de preview,
no desplegament de producció. GET /health/ready al port 3000 comprova API i BD.

Arrencada si cal:

```sh
docker -H unix:///run/codex-docker/docker.sock start comunitapp-postgres-1 comunitapp-preview-api comunitapp-preview-web
```
 No cal el procés Node temporal antic. Després de
cada build, recarregar el navegador per utilitzar la nova versió dels assets.

Validació: 60 proves Angular (18 fitxers), build de producció correcte i
extracció i18n (482 missatges). Bundle inicial de 506,58 kB amb advertiment
sobre el llindar orientatiu de 500 kB; no s'han ampliat els pressupostos.
Chromium comprova enrere/endavant natius, recàrrega i entrada directa,
retorns sense bucles, canvi/restauració de comunitat, titularitats, formularis,
persones, despeses, alta global i gestió central de coeficients. Validació
visual en mòbil/escriptori i assert de cap POST/PUT/PATCH/DELETE durant aquests
recorreguts (excepte el login). No s'han alterat dades de negoci.

## Importació d'extractes: requisit pendent (8 de desembre de 2026)

L'usuari demana importar extractes mensuals per proposar despeses i detectar
les ja entrades, sense incorporar-les automàticament. PROJECT, fase 2 de
ROADMAP i ADR 0016 defineixen el flux. Primera iteració proposada CSV, XLSX
després amb el mateix port normalitzat. Confirmar columnes, revisar files,
mostrar candidates amb motiu i permetre crear/vincular/ignorar/deixar pendent.
Distingir ja importat, despesa vinculada i possible coincidència; evitar
assumir que data/import iguals impliquen duplicat. No marcar pagaments ni
conciliar en importar. Idempotència, auditoria i aïllament per compte/comunitat.

És documentació de requisits; el codi encara només gestiona categories, no
Expense ni comptes/moviments. Cal el registre de despeses i comptes abans
d'habilitar la comparació real i la confirmació. No hi ha parser, dependències,
migracions, fitxers bancaris reals ni dades econòmiques afegides en aquest canvi.

## Lector CSV implementat; política de moneda pendent

Després de «Segueix implem», s'ha completat la part independent de la moneda:
Application/Banking/StatementParsing.cs i Infrastructure/Banking/CsvBankStatementParser.cs,
registrat amb DI. Retorna preview amb codis d'error; no té accés a persistència.
Mapping explícit, imports signats o càrrec/abonament, dates civils, UTF/BOM,
cometes/multilínia, capçalera opcional, zero i càrrecs repetits. No arrodoneix.
Límits 2 MiB/10.000 registres/100 columnes/4.000 caràcters per camp i cancel·lació.

Pregunta pendent a l'usuari via request_user_input_async: començar només amb
EUR/2 decimals sense arrodonir, o monedes/precisió configurables? AGENTS.md
obliga a confirmar les decisions que afecten diners. No s'ha rebut resposta
ni s'ha aplicat una política per defecte al registre econòmic. Expense, comptes,
lots persistents, API/UI d'importació, coincidències i confirmació continuen
pendents. El lector accepta un paràmetre tècnic d'escala; això no és una tria
monetària del producte. Continuar amb el registre quan es resolgui la pregunta.

Per proves PostgreSQL de sessió utilitzar una BD dedicada verge en cada execució:
la BD antiga de proves acumulava comunitats i la prova global que llegeix una
primera pàgina fallava per l'acumulació de dades. La suite va passar amb una BD
nova temporal, eliminada en acabar. La BD de preview/pilot no s'ha modificat.

Validació del lector: 17 casos de parser i 4 comprovacions d'arquitectura
correctes. La suite prèvia completa de backend va passar amb 79 proves
unitàries i 51 API/PostgreSQL sobre una BD de proves verge; després s'ha
verificat també el nou cas de traçabilitat amb registres buits. No hi ha canvis
de frontend; la CI executa igualment el build i la suite habitual completa.

## EUR/2 decimals i importació assistida operativa · 8 de desembre de 2026

Confirmació explícita: només EUR, fins a 2 decimals, sense arrodonir. Resol la
pregunta de moneda anterior. Registre manual de despeses immutable i comptes
amb nom/currency/auditoria (sense IBAN ni saldo). Crear/consultar, sense UPDATE
ni DELETE econòmics. Imports textuals a API/UI, decimal i numeric(28,2) al servidor.

CSV amb preparació persistent, mapping explícit, comprovació EUR, errors per
fila i recuperació del mateix lot en reimportar els mateixos bytes/mapping.
Candidats per import i marques de files semblants, sense confirmar duplicats
per similitud. Create/Link/Ignore expressos, Pending per defecte. Crear amb
coincidències requereix reconeixement explícit; revalidació al servidor dins
de transacció. Altes i decisions idempotents, amb actor/instant del servidor,
versions, advisory lock i FK compostes. Rollback de migració protegit.
Cap alta automàtica, pagament, saldo ni conciliació. Vegeu ADR 0017.

Despeses ara mostra Registre/Categories/Comptes/Extractes; taules ZardUI,
checkbox oficial, formularis separats, opcions al darrer th, refresh al peu,
lookup paginat i navegació per URL. Es descarten fitxers i respostes antigues
quan canvia el context. XLSX, perfils persistents, rectificacions i conciliació
continuen pendents. La migració afegeix taules, preservant dades existents.

La pregunta de moneda queda resolta amb «Eur 2 decimals de moment nomes eur».
No tornar a demanar aquesta confirmació. Migració
20261208090506_ExpenseLedgerAndStatementReview aplicada a la previsualització,
amb còpia privada prèvia a /tmp/comunitapp-pre-finance-preview.dump. Cap compte,
despesa o extracte s'ha sembrat a la comunitat pilot. Les dades de navegador
són fictícies i només a la comunitat de proves 0cf15e62-0192-4893-874d-af6d384fc862.
La prova e2e és /tmp/comunitapp-browser-test/finance-flow.cjs. El proxy Nginx local
admet 3 MiB de request; l'API limita el fitxer a 2 MiB i el formulari a 2 MiB+64 KiB.
Després de reiniciar l'API, esperar GET /health/ready = 200 abans d'obrir/login.

Validació d'aquest increment: 89 proves Application i 56 API/arquitectura amb
PostgreSQL real, més 63 proves Angular (208 en total). Flux de navegador
verificat en escriptori i mòbil: alta manual, precisió, preparació sense altes,
vinculació, confirmació amb coincidències, reimportació i navegació. Build
correcte amb avís de bundle inicial: 511,02 kB davant pressupost de 500 kB;
635 missatges i18n extrets. Cap augment del pressupost configurat.

La migració addicional 20261208094415_IndexStatementSimilarity indexa
CommunityId/Date/SignedAmount per a la cerca de files semblants. Aplicada a la
previsualització; model EF sincronitzat amb les migracions.

## Perfils CSV per compte · 8 de desembre de 2026

ADR 0018 implementat. StatementImportProfile immutable i CsvStatementLayout de
Domain amb les invariants de mapping compartides pel parser. Port/repositori,
servei i controlador propis. Perfils per compte/comunitat, nom únic, creador i
instant UTC; format CSV versió 1/EUR. JSONB intern d'Infrastructure, FK composta,
índexs i INSERT autoritzat dins de transacció. Clau de reintent; no hi ha edició
ni eliminació de perfils: desar un canvi amb nom nou. No canviar l'empremta dels
lots ja importats ni interpretar el perfil com a confirmació d'EUR o de despeses.

UI específica StatementImportProfiles dins de Despeses → Extractes → Importa:
selector paginat/cerca, aplicació expressa, configuració manual editable i alta
sense fitxer. Aplicar i canviar de compte desmarquen EUR. Respostes d'un altre
context/després de destruir el component descartades; no sobreescriu canvis
manuals fets durant una càrrega. Perfils no contenen fitxers, files ni IBAN.

Migració 20261208105459_StatementImportProfiles aplicada a la previsualització,
amb còpia privada prèvia /tmp/comunitapp-pre-profiles-preview.dump (mai publicar).
Model EF sense canvis pendents. Dades de prova només a la comunitat fictícia
0cf15e62-0192-4893-874d-af6d384fc862. Cap modificació al Carrer del Teatre, 8.
Script de navegador /tmp/comunitapp-browser-test/profile-flow.cjs; captures
/tmp/comunitapp-profiles-desktop.png i /tmp/comunitapp-profiles-mobile.png.
XLSX, revisió/arxiu de perfils, rectificacions i conciliació resten pendents.

Validació de l'increment: 94 proves Application, 57 API/arquitectura amb
PostgreSQL real i 68 Angular (219). Build correcte, model EF sincronitzat i
655 missatges i18n. Bundle inicial 511,19 kB amb advertiment sobre 500 kB;
no s'han modificat pressupostos. Recorregut Chromium de desat sense fitxer,
recuperació després de recarregar, aplicació completa, nova confirmació EUR,
paginació, duplicat de nom, canvi de compte i càrrega amb perfil. Vistes
390/1440 px sense desbordament i sense errors JavaScript. Les proves de navegador
no creen despeses; el lot de prova queda Pending a la comunitat fictícia.

## Importació XLSX · 8 de desembre de 2026

ADR 0019 implementat. IWorkbookStatementParser a Application, lector OOXML acotat
a Infrastructure i normalitzador compartit amb CSV. Cap dependència afegida i
cap migració de BD. .xlsx només, no .xls/.xlsm. Full de càlcul visible triat
explícitament, dates 1900/1904 i imports expandits exactament, sense float/double.
Fórmules en columnes seleccionades i cel·les invàlides bloquegen la fila; els
resultats de fórmules en memòria cau no s'utilitzen. Dates amb fracció horària
invàlides, serial 60/1900 invàlid. Vegeu ADR per tots els límits ZIP/XML/cel·les.

POST /bank-accounts/{account}/statement-workbook retorna fulls amb autorització
local/CSRF i sense escriptures. La càrrega existent admet .xlsx i sheetId.
Hash original de bytes; mapping amb prefix xlsx-v1/EUR/2/full, separador CSV
canonitzat. Els lots CSV anteriors mantenen el seu hash i contracte. Mateix
fitxer/full/mapping recupera el lot i les decisions; altres fulls són lots
separats. Confirmar una despesa continua essent una operació expressa.

UI de Despeses → Extractes → Importa, accepta CSV i Excel, mostra la tria de
full en detectar .xlsx. Sense selecció automàtica. Canviar de full, fitxer o
compte desmarca EUR; canvis de context descarten metadades/respostes antigues.
Els perfils existents reutilitzen columnes, sense desar la tria del full.

Previsualització API reiniciada i /health/ready verificat. Cap alteració al
Carrer del Teatre, 8. Proves de navegador a la comunitat fictícia
0cf15e62-0192-4893-874d-af6d384fc862. Script /tmp/comunitapp-browser-test/xlsx-flow.cjs,
llibre fictici generat amb openpyxl a /tmp/comunitapp-fictional-statement.xlsx
(sense dependència de producte; biblioteca ja disponible a l'entorn).
Captures /tmp/comunitapp-xlsx-{upload,review}-{desktop,mobile}.png i context
fictici /tmp/comunitapp-xlsx-context.json. Importar només prepara files; la prova
crea una única despesa fictícia mitjançant confirmació expressa de la UI.

Validació: 95 proves Application, 89 API/arquitectura/PostgreSQL i 70 Angular
(254). Suite completa prèvia de backend i comprovació addicional del nou cas de
fulls de gràfics; normalitzador CSV sense regressions. Build correcte i model EF
sense canvis pendents. 665 missatges i18n. Bundle inicial 511,19 kB amb avís
sobre 500 kB, sense canviar pressupostos. Chromium amb llibre openpyxl fictici,
tria de full, errors per fila, confirmació expressa, reimportació, diferents
fulls, recàrrega i mòbil; cap despesa automàtica ni errors JavaScript.

## Resum i CSV de despeses · 8 de desembre de 2026

ADR 0020 implementat. GET /api/communities/{community}/expense-report i /export,
només administració local. Dates inicial/final inclusives i opcionals, cerca de
concepte, ordenació i pàgina. Totals i recompte de tot el filtre en instantània
RepeatableRead; SUM numeric es materialitza com a text per evitar overflow.
No es modifiquen despeses ni decisions bancàries. Cap migració ni dependència.

ExpenseReportService/BaseLogic amb IExpenseReportReader i IExpenseCsvWriter;
ExpenseReportReader/BaseRepository i ExpenseCsvWriter a Infrastructure.
Controlador BaseController només adapta HTTP. Exportació CSV UTF-8 BOM, punt i
coma, dades escapades, imports exactes de dos decimals, protecció de fórmules,
GUID d'origen i auditoria UTC. Fins a 5.000 files; si n'hi ha més, error abans de
generar contingut, mai truncament. No-store, attachment i nosniff.

UI Resum dins de Despeses, component lazy amb defer conservat en memòria quan
s'obre una despesa. En tornar, recarrega amb filtres/pàgina anteriors. Recàrrega
completa manté la ruta i neteja filtres (no URL/history/localStorage amb text).
Canvi de comunitat neteja estat i invalida lectures/descàrregues anteriors.
Opcions a l'últim th, refresh al peu i icona de descàrrega. Preferències de
mida/densitat compartides, taula en mòbil amb scroll local.

API de previsualització reiniciada i healthy. Prova Chromium a la comunitat
fictícia 0cf15e62-0192-4893-874d-af6d384fc862; seed de 14 despeses clarament
fictícies (13 al període de prova i una fora). El Carrer del Teatre, 8 no s'ha
modificat i continua sense despeses. Script /tmp/comunitapp-browser-test/report-flow.cjs,
context a /tmp/comunitapp-report-context.json i CSV a /tmp/comunitapp-expense-report.csv.
La segona execució del script reutilitza el mateix seed fictici; la primera
aturada va ser un selector de prova de la mida de pàgina, ja corregit al script.
Les accions posteriors al seed són exclusivament GET; cap POST/PUT/PATCH/DELETE.

Validació: 96 proves Application, 94 API/arquitectura/PostgreSQL i 74 Angular
(264). Model EF sense canvis pendents. Build correcte amb advertiment de bundle
inicial 512,00 kB davant 500 kB, sense modificar pressupostos; 694 missatges i18n.
Chromium a 390/1440 px: dates límit, totals globals, paginació/ordre, menú de taula,
retorn natiu conservant filtres, dates invàlides i recàrrega. CSV descarregat i
llegit amb un parser independent: 13 files, suma exacta 78.22, dates inclusives,
cometes/salts preservats i fórmula neutralitzada. Cap error JavaScript.

## 8-12-2026 · Accés comunitari vinculat a persona (ADR 0021)

Regla confirmada: Person pot existir sense compte; CommunityMembership requereix
PersonId de la mateixa comunitat. Comptes globals separats. Persona no es crea
ni s’enllaça per coincidència de correu. Un compte pot participar en comunitats
diferents amb fitxa local; un compte/persona únic dins de cada comunitat.

Nou port ICommunityUserRepository + CommunityUserService i controlador; nova
secció Usuaris per administradors locals. Llista totes les persones, invitació
sobre persona existent, revocació, activar/desactivar amb motiu/versió i historial
amb autor. Acceptació separada. No s’envien correus. Canvis de rol locals per UI
pendents de resposta a la pregunta enviada; API rebutja Administrator fins que
es confirmi. El CLI existent d’assignació local incorpora auditoria. No ampliar
permisos globals ni habilitar rols des del client sense resoldre aquesta decisió.

IsEnabled local, filtre EF i guard explícit en SQL; desactivar té efecte amb
cookies existents, conserva persona/titularitats i no afecta altres comunitats.
Bloqueig transaccional per comunitat compartit entre invitacions i canvis;
auditoria immutable atòmica, versions, protecció de propi accés i darrer admin.
FK composta, índex únic i PersonId no nul a BD. Històric d’invitacions sense
persona nullable però inhabilitat, mai un accés comunitari sense persona.

Migració en dues etapes: PrepareCommunityPersonLinks, mapa explícit revisat,
RequireCommunityPersonAndAccessAudit. La final s’atura davant de vincles absents
o incorrectes; cap seed automàtic de persones. Down protegit per conservar
històric. Previsualització: API aturada, pg_dump privat a
/tmp/comunitapp-pre-users-preview.dump, sis pertinences fictícies @example.test
vinculades explícitament a sis fitxes noves «Accés fictici · …». Mapa privat a
/tmp/comunitapp-membership-person-map.json. Cap persona anterior, finca,
titularitat ni dada financera modificada. Les dues migracions aplicades, model
EF sense canvis pendents i API reiniciada. No traslladar aquest seed a dades reals.

Validació automatitzada: 98 Application + 98 API/arquitectura/PostgreSQL real +
78 Angular = 274 proves passades. Build correcte, 761 missatges i18n. Advertiment
existent de bundle inicial: 507,78 kB davant de 500 kB; pressupost no modificat.

Chromium verificat a 1440 i 390 px: persona sense compte, invitació vinculada amb
correu d’accés diferent del de contacte, acceptació i inici de sessió, denegació
de gestió a membres, desactivació immediata amb cookie prèvia, reactivació amb
mateix compte/persona, revocació, historial amb autor, propi accés de només
lectura, menú/densitat, recàrrega i codi privat netejat en navegar. Cap error JS
ni desbordament horitzontal de pàgina; taula amb scroll local en mòbil. Les dues
primeres execucions de l’script es van aturar per expectatives del navegador
(back tornava a editor) i selector ambigu d’historial, no per errors de producte;
continuació completada sense crear més fitxes. Quatre persones de prova en la
comunitat fictícia, un compte nou acceptat. Scripts a
/tmp/comunitapp-browser-test/users-flow.cjs i users-finish.cjs; captures
/tmp/comunitapp-users-{desktop,mobile,history}.png. Dades i secrets de prova fora
Git. Cap correu enviat ni desplegament a producció.

## 8-12-2026 · Nomenaments reservats a globals i nous requisits de junta

L’usuari resol la pregunta anterior: només administradors globals poden nomenar
administradors de comunitat. La retirada també queda reservada al global.
Substitueix la nota pendent del bloc anterior; no habilitar rols als locals.

Implementat cas d’ús/port/repositori/controlador separats per rols comunitaris,
ruta /api/platform/communities/{communityId}/administrators. A la UI global
Comunitats, icona d’escut → Administradors de comunitat. Selecció d’un compte
existent amb persona; promoció només si actiu, retirada amb successor perquè
no es pot retirar l’últim administrador actiu. No crea persona/compte/vincle,
no canvia IsEnabled ni concedeix rols globals. Onboarding íntegre d’una comunitat
buida continua pendent. Operador de servidor conserva setup inicial auditat.

Autorització global a Application i BD, incloses lectures i UPDATE SQL. Bloqueig
transaccional compartit per comunitat, versió/motiu/auditoria atòmics. Global no
necessita persona local ni obté accés implícit a dades locals. La gestió local
protegeix tots els administradors, encara que n’hi hagi més d’un: no es poden
canviar rols ni desactivar administradors per eludir la regla. Pot administrar
accessos de membres ordinaris. No hi ha migració nova ni dependències noves.

Revisió Chromium amb dades fictícies existents: nomenament global, local rebutjat
(403) a l’API de plataforma, camp de rol local rebutjat (400), desactivació local
d’un altre administrador rebutjada (409), retirada global, permisos immediats amb
cookie existent, recàrrega directa a editor i taula responsive 1440/390 px.
Membre de prova restaurat al rol original. Sense errors JS ni desbordament de
pàgina; historial de nomenament/retirada conservat. Script
/tmp/comunitapp-browser-test/global-roles.cjs; captures
/tmp/comunitapp-global-roles-{desktop,mobile}.png. Primera execució abans de
readiness de l’API no va arribar a iniciar sessió; segona completada sense canvis
addicionals de dades de prova.

Nou requisit de l’usuari: Configuració → Càrrecs de junta, president obligatori,
altres càrrecs definibles per comunitat, vinculats a persones amb o sense usuari,
històric i renovacions. Separat dels rols tècnics: ser president no concedeix
administració de l’app. Integració amb acta emmagatzemada explícitament pendent
fins al mòdul documents. Registrat a PROJECT/ROADMAP, encara no implementat.
Pregunta enviada sobre gestió per administradors locals, càrrec amb titular únic,
persona amb diversos càrrecs i junta en esborrany fins confirmar un president;
pendent de resposta abans de fixar aquestes regles i l’esquema. No inventar
criteris estatutaris ni sobreescriure nomenaments anteriors en renovar.

Validació d’aquest increment: 99 Application + 100 API/arquitectura/PostgreSQL
real + 81 Angular = 280 proves passades. Inclou retirada global concurrent
(protecció d’un administrador actiu), rollback si falla l’auditoria, versions,
aïllament i revocació del rol global de l’actor. Build correcte i 795 missatges
i18n; advertiment de bundle inicial 508,18 kB davant de 500 kB, pressupost intacte.

## 8-12-2026 · Càrrecs de junta implementats (ADR 0022)

L’usuari confirma el criteri enviat: administradors locals gestionen càrrecs
sobre persones existents amb o sense usuari; persona pot acumular càrrecs;
un titular per càrrec; esborrany fins confirmar exactament un president.
Substitueix la nota pendent del bloc anterior. L’enllaç amb actes emmagatzemades
continua explícitament pendent del mòdul documents.

Nou mòdul Governance: Domain BoardRevision + BoardSeat immutables; Application
BoardService/IBoardRepository/DTOs/FluentValidation; Infrastructure BoardRepository
(BaseRepository); API BoardController (BaseController, CSRF, no-store). No hi ha
noves dependències. Els càrrecs no creen usuaris ni concedeixen rols tècnics.
Un global sense administració local no pot gestionar juntes. Gestió d’admins
comunitaris continua reservada als globals (ADR 0021), independent dels càrrecs.

Fotografies completes versionades amb càrrec/nom/persona, data civil d’inici,
actor/UTC/motiu. President incorporat estable, no eliminable ni reanomenable.
Altres càrrecs add/rename/remove en esborrany; noms únics, màxim 100. Confirmar
exigeix president assignat; altres càrrecs poden quedar vacants. Cada confirmació
és una renovació, fins i tot si repeteix persones. Darrer confirmat és el vigent;
un esborrany posterior no el substitueix. Historial conserva totes les versions,
també esborranys. Noms de càrrec històrics; nom de persona resolt des de fitxa.

Dates DateOnly: esborrany pot planificar futur; confirmació no futura segons zona
comunitat ni anterior a la confirmació vigent. Mateix dia permès (ordre versió/UTC).
Sense durades de mandat ni efectes jurídics inventats. Per afegir històric antic,
registrar confirmacions en ordre cronològic; no s’editen versions anteriors.

Transacció compartida metadades/càrrecs, guard SQL d’administrador actiu, versions
i lock comunitari compartit amb gestió d’accessos. FK comunitat/versió/persona,
unique i president únic amb trigger diferit que exigeix fotografia completa i
president assignat si confirmat. Triggers d’immutabilitat UPDATE/DELETE. Down
bloquejat si hi ha historial. Migration 20261208224141_CommunityBoardHistory.
Model EF verificat sense canvis pendents. No es creen càrrecs assignats ni
persones per migració o GET.

UI lazy Configuració → Càrrecs de junta, ZardUI oficial: vigent, editor de junta,
alta/nom de càrrec, selector de persona amb cerca/paginació, historial paginat i
detall històric de només lectura. Subpanells a URL amb IDs; formulari en memòria,
cap autosave. Recarregar recupera l’esborrany desat. Densitat/opcions últim th,
refresh peu, icones accessibles i taules amb scroll local en mòbil. Canvi de
comunitat neteja dades immediatament i invalida lectures/operacions anteriors.

Previsualització migrada amb API aturada i pg_dump privat a
/tmp/comunitapp-before-board-preview.dump. Reiniciada i operativa. Cap dada
existent, persona, usuari, titularitat ni finances canviades per migració.
Chromium: quatre versions fictícies a 0cf15e62-0192-4893-874d-af6d384fc862 (esborrany,
primera junta, esborrany renovació i confirmació renovació). President inicial
és persona fictícia sense compte, també secretari; successor és una altra persona
fictícia existent. Reanomenar Secretari→Secretaria conserva nom antic a historial.
Cap compte creat ni rol tècnic canviat. Carrer del Teatre 8 sense junta assignada.

Recorregut verificat: entrada des de settings, president no eliminable i vacant
només esborrany, persona offline amb dos càrrecs, confirmació, esborrany no altera
vigent, reload reprèn esborrany, successor, historial/detall readonly, native back
i reload, taules/menú en 1440/390 px. Cap error JS ni overflow de pàgina. Script
/tmp/comunitapp-browser-test/board-flow.cjs (requereix board buit; no repetir
sobre aquestes dades), resultats /tmp/comunitapp-board-browser-result.json i
captures /tmp/comunitapp-board-{desktop,mobile,history-mobile}.png. Dades fictícies
fora Git; no correus ni producció. Per repetir proves, crear comunitat fictícia
dedicada o fer script read-only sobre les versions conservades.

Validació final: 102 Application + 103 API/arquitectura/PostgreSQL real + 85 Angular
= 290 proves passades. Inclou permisos/CSRF, global sense pertinença local denegat,
persona sense compte, titular compartit entre càrrecs, president obligatori,
versions concurrents, rollback atòmic, FK tenant i immutabilitat/Down protegits.
Model EF sense canvis pendents. Build correcte i 873 missatges i18n. Advertiment
existent de bundle inicial: 509,39 kB davant de 500 kB, pressupost no modificat.

## 9-12-2026 · Revisió dels canvis de l’usuari i continuïtat

Després del push oblidat, integrats per fast-forward sis commits publicats:
fae7b55 arxiu/restauració, 06adb82 globals administren totes les comunitats,
e837d87 ADR 0023/0024, 7b40a03 UI arxiu de finques, 9088f13 Veïns unifica Persones
+ Usuaris i 8df556c selector viu sense accents. Base de l’increment: 8df556c.
AGENTS no ha canviat. ADR 0024 és una decisió explícita nova: substitueix els
blocs anteriors que impedien administrar dades locals als globals. Els globals
no requereixen persona ni pertinença local; només ells nomenen/retiren admins
locals. La funció comunitapp_can_administer manté la verificació a cada SQL.

Revisió inicial: backend 108 Application + 104 API correctes; UI amb sis proves
antigues desactualitzades (Persones→Veïns, acceptació fora nav local i selector
sense select). Actualitzades a la nova UI i afegides proves de regressió.

Tancats buits d’arxiu: bloqueig comunitari compartit amb altes/rectificacions
de titularitat, invitacions, accessos i juntes; «avui» segons zona comunitària.
No es poden acceptar/emprar invitacions, reactivar accessos ni nomenar càrrecs
sobre persona arxivada. Restaurar recupera candidats subjectes a versions,
caducitat, emissor i resta de regles. Cap identitat o titularitat es reassigna.
La UI rebutja controls d’accés sobre fitxa arxivada i descarta mutacions tardanes
al canviar de context. Missatges de desat no es perden pel retorn normal a llista.

Historial d’accés ara accessible des del detall de Veïns; subpanells user-invite
/user-history a la ruta de persona per back/forward/reload. Codis mai a URL i
nets quan es canvia de vista. Recarrega correcta encara que el mateix Guid de
persona existeixi en dos tenants. Filtres d’arxiu i opcions del selector amb
components oficials ZardUI ja presents, sense components ni paquets nous.

Cerca viva amb espera de 200 ms i pàgines remotes de 50, no prefetch de tot el
catàleg. Cerca literal insensible a majúscules/accents a Infrastructure, amb
unaccent de PostgreSQL, noms originals preservats i comodins escapats. Extensió
estàndard disponible a PostgreSQL 17-alpine verificada i instal·lada a public;
cap dependència NuGet/npm nova. La seva instal·lació utilitza lock de BD per
serialitzar migradors d’esquemes diferents; Down la conserva perquè és compartida
i no conté dades de comunitat. Els tests PostgreSQL utilitzen esquemes privats
sense public al search_path: EF mapeja explícitament public.unaccent.

Migracions addicionals no publicades prèviament:
20261209222722_AccentInsensitivePersonSearch i 20261209222958_PreserveArchiveHistory.
La segona protegeix UPDATE/DELETE d’ArchiveAudits i impedeix baixar més enllà
si hi ha auditoria o entitats arxivades. No es modifica la migració ja publicada
d’arxiu. Model EF sense canvis pendents. Important: mantenir explícitament public
al HasPostgresExtension dels dos designers i snapshot; el scaffolding Npgsql
ha generat aquesta extensió sense l’esquema explícit, i cal comprovar el model
abans de publicar qualsevol migració futura. S’han eliminat els scaffolds
temporals de diagnòstic, no formen part de la solució.

Previsualització: API aturada, pg_dump privat a /tmp/comunitapp-before-dec9-review.dump,
migracions d’usuari + les dues addicionals aplicades, API reiniciada. Cap seed
ni pertinença sintètica introduïts per les migracions. Runtime/model sincronitzats.

Chromium verificat amb comunitat fictícia nova
6724f1ba-ca27-4f8c-a07a-d91543bdbaab: alta íntegra per UI global de comunitat i persona
inicial, invitació privada, acceptació amb compte nou, nomenament del primer
administrador local i entrada amb menú d’administració local. No s’ha creat
persona ni pertinença per al global. Historial d’accés amb reload/back; codi net.

Veí fictici José Àlex sense compte: cerca jose alex, arxiu/restauració amb motiu,
visibilitat del filtre i accés digital arxivat protegit. Finca fictícia arxivada
i restaurada. Selector en viu: una sola pàgina inicial, consulta amb text sense
accents i alta explícita d’una titularitat històrica tancada 2020–2025. No crea
compte al veí. Vistes 1440/390 px sense errors JS ni overflow de pàgina. El pilot
Carrer del Teatre 8 i la seva titularitat/finances no s’han modificat.

Scripts /tmp/comunitapp-browser-test/dec9-review*.cjs i context privat
/tmp/comunitapp-dec9-review-context.json. Primer script va arribar a completar
l’onboarding; es va aturar per selector ambigu de Veïns (nav+card). Continuacions
sobre les mateixes dades: detectat i corregit el missatge d’arxiu després de
navegar; una espera posterior requeria fila, perquè la badge d’arxiu altera el
text exacte de cel·la. Script dec9-review-complete.cjs completat amb èxit sense
crear més entitats. Captures /tmp/comunitapp-dec9-neighbours-{desktop,mobile}.png.
No repetir aquests scripts sobre dades actuals sense adaptar-los; no correus
ni producció. Actor/persona/propietat ficticis registrats al context privat.

Validació final: 108 Application + 108 API/arquitectura/PostgreSQL + 90 Angular =
306 proves passades. Inclou cursa arxiu/titularitat, límits de dates Madrid/Honolulu,
persona arxivada/invitacions/junta/reactivació, immutabilitat/Down i cerca literal,
accents, paginació i aïllament. Build correcte, model EF sincronitzat, 899 missatges
i18n. Advertiment existent de bundle inicial: 510,59 kB davant de 500 kB; no s’ha
modificat el pressupost. Efecte econòmic de finques arxivades sobre futurs
repartiments pendent de concretar; no es reinterpreten totals/coeficients ara.


## 10-12-2026 · Validació dels últims canvis (4d23f2c)

Integrats per fast-forward nou commits de l’usuari (aa7fd65…4d23f2c): ignorar .vs,
CommunityIsolationHttpTests, actualització de continuïtat/full de ruta i
scripts/seed-pilot.ps1 amb BOM, paginació i diagnòstic d’errors. Cap canvi de
lògica de l’aplicació en aquest conjunt. No s’ha avançat a cap mòdul nou.

Validació completa local: 108 Application + 109 API/arquitectura/PostgreSQL real
+ 90 Angular = 307 proves passades. Build correcte; mateix advertiment de bundle
inicial 510,59 kB davant de 500 kB, sense canviar pressupost. Model EF sense
canvis pendents. Reforçada la nova prova HTTP: llista/consulta/alta/edició i
restauració de finques alienes retornen 404; IDs aliens en titularitats exigeixen
404 explícit (un 500 ja no satisfà la prova). Verificat que no canvia el nom de
la finca aliena ni apareix auditoria d’arxiu. Cas reforçat tornat a executar amb
PostgreSQL: passat. No hi ha canvis a controladors/serveis/repositoris ni a la UI.

PowerShell 7.5 instal·lat temporalment com a eina .NET en /tmp, amb execució del
pwsh.dll Unix sota .NET 10 i DOTNET_ROLL_FORWARD=Major (el shim de la tool amb
--allow-roll-forward contenia configuracions incompatibles). Sintaxi del fitxer
validada amb el parser real; UTF-8 amb BOM preservat. Eina desinstal·lada al final
per recuperar espai; cap dependència ni canvi de paquets al repositori.

Script executat realment contra una API HTTPS temporal a localhost:5443 i una
BD PostgreSQL acabada de crear, amb un únic global fictici creat per setup local.
Certificat de prova nou amb SAN localhost i confiança explícita per procés,
sense desactivar verificació TLS. La primera preparació va detectar que el
certificat antic de desenvolupament havia caducat; la segona va utilitzar el
certificat propi del test. Cap canvi als certificats de la previsualització.

Resultat: 1 comunitat, 8 finques, 10 persones, 11 titularitats; 1 període tancat,
2 finques amb cotitularitat i màxim 2 finques per persona. Noms amb Núria/Òscar/Èlia
retornen intactes per l’API. Només hi ha el compte global inicial i 0 pertinences:
el seed no crea usuaris ni persona fictícia per a l’actor. Segona execució amb
el mateix nom retorna sense canvis, titularitats continuen sent 11. Zona horària
invàlida provoca error que identifica POST /api/communities i inclou el detall
HTTP, comprovant el gestor d’errors publicat.

Limitació confirmada i documentada a ajuda de l’script/README: és una càrrega de
creació única, no transaccional global ni reprenable. Es va simular una càrrega
interrompuda deixant una comunitat buida: un altre intent retorna 0 i «Nothing
to do», mantenint-la incompleta. És l’aturada per nom existent definida per
l’script, no una comprovació de completesa. No s’ha canviat aquest comportament
ni s’han afegit reparacions/escriptures automàtiques sobre comunitats existents.
Cal inspecció manual o un nom fictici nou. El checkbox del pilot al ROADMAP ara
reflecteix la generació verificada, no un desplegament ni importació de dades reals.

Harness temporal /tmp/comunitapp-validate-pilot.py, resum
/tmp/comunitapp-pilot-validation-result.json i logs /tmp/comunitapp-pilot-*.log.
Per repetir-lo cal preparar PowerShell i un certificat vigent de nou. BD i API
temporals eliminades/aturades al final, port 5443 alliberat. Cap dada de la
previsualització ni del pilot existent modificada, cap correu ni producció.
