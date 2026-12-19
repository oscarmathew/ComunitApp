# ComunitAPP — Definició del producte

**Visió:** La gestió de la teva comunitat, fàcil i transparent. Plataforma web per autogestió de comunitats de propietaris, amb futur portal del propietari i app mòbil. Primer pilot: Carrer del Teatre 8, Valls. Producte genèric multicomunitat des del principi.

## Del pilot al servei comercial

El president de la comunitat pilot assumirà inicialment desenvolupament, desplegaments i manteniment. Primer validarem l’autogestió a Valls. Després contrastarem amb gestories i administradors de finques locals si l’automatització estalvia prou hores per justificar una subscripció. L’expansió territorial dependrà de la demanda i del cost de suport. Caldrà validar les particularitats de la propietat horitzontal catalana i mantenir separades les regles de cada comunitat. Català i castellà han de tenir cobertura equivalent en els fluxos comercials, incloses les respostes assistides.

### Assistència integrada als fluxos futurs

- **Veïnat.** Consultar estatuts, reglament, convivència, actes i acords amb fonts. Veure convocatòries i rebuts propis. Descriure una incidència, adjuntar fotos, revisar possibles duplicats, confirmar l’alta i consultar-ne l’estat. Preparar sol·licituds a l’administrador.
- **Presidència.** Recuperar antecedents, preparar reunions, ordres del dia i esborranys d’acta, comparar pressupostos, resumir incidències pendents i redactar comunicacions. Assenyalar possibles contradiccions amb estatuts i acords per revisar-les.
- **Gestoria.** Classificar correus i documents, suggerir comunitat i persona, destacar urgències i consultes estatutàries, proposar incidències i preparar respostes amb articles, acords i discrepàncies. Extreure camps de factures i pressupostos, resumir diàriament correus i tasques i consultar en llenguatge natural les comunitats assignades.

Abans del pilot comercial, cronometrar una mostra de tasques manuals per tipus i idioma. Repetir amb assistència comptant verificació, correccions i errors. Comparar hores netes estalviades per comunitat i mes, urgències omeses, cost i disposició a pagar. L’usuari ha de poder completar la feina si la IA falla.

Vegeu el [full de ruta](ROADMAP.md) i els [criteris tècnics i decisions obertes](docs/adr/0034-evolucio-saas-ia.md).

## Perfils i domini
Una persona pot ser propietària de diverses finques i pertànyer a diverses comunitats. Una finca pot tenir diversos titulars. Un propietari no necessita tenir un usuari de l'aplicació. Cal conservar l'històric de titularitats, coeficients, càrrecs i regles amb vigència temporal. Distingir propietat, drets de vot, representació i permisos informàtics.

El vincle de titularitat és molts a molts: una persona pot tenir diversos
habitatges o locals, i una finca pot tenir diversos propietaris simultanis.
Cada vincle conserva els seus períodes i historial dins de la comunitat.

Entitats candidates (no esquema definitiu): Community, CommunityMembership, User, Property, Person, Ownership, GovernanceAppointment, ParticipationQuota, ExpenseCategory, AllocationRule, Budget, BudgetLine, Assessment, Fee, Receipt, Expense, Income, BankAccount, BankTransaction, SepaMandate, CollectionBatch, CollectionBatchItem, Meeting, AgendaItem, Attendance, Proxy, Vote, Resolution, Minute, Incident, Supplier, Contract, InsurancePolicy, Document, CalendarEvent, Announcement, AuditLog.

## Mòduls funcionals
| Mòdul | Abast |
|---|---|
| Tauler | Saldo, pressupost vs. real, rebuts pendents, incidències i agenda |
| Comunitats i finques | Dades generals, habitatges, locals, coeficients, titularitats, càrrecs i regles |
| Comptabilitat | Ingressos/despeses, pressupost anual, fons de reserva, repartiments, quotes i derrames, saldos i exportació |
| Rebuts i remeses | Mandats, rebuts, lots SEPA, fitxer bancari, devolucions i conciliació |
| Juntes | Convocatòria, ordre del dia, assistència, representació, votacions, acords i actes PDF |
| Incidències | Alta, fotos, responsable, estat, historial i seguiment |
| Proveïdors | Contactes, pressupostos, contractes, assegurances i venciments |
| Documents | Factures, actes, estatuts, contractes, permisos i classificació |
| Agenda | Juntes, manteniment, venciments i recordatoris |
| Comunicacions | Avisos, correu, historial i eventual confirmació de lectura |
| Portal propietari | Consulta autoritzada de rebuts, documents, avisos i incidències pròpies |

## Comptabilitat comunitària
Construir una capa econòmica específica, no un ERP de comptabilitat empresarial complet. Separar pressupost, obligació de pagament, rebut i moviment bancari. Permetre quotes ordinàries i extraordinàries, categories de despesa, regles de repartiment configurables i amb vigència. Conservar snapshots del repartiment i titularitat quan es consolida una obligació. L’administrador confirma el saldo bancari de tancament i la seva data per compte. El net conciliat posterior es mostra per separat. Emetre rebuts no modifica cap d’aquests imports. El fons de reserva s'ha de poder seguir separadament.

Proposta de repartiment: normalitzar els coeficients dels participants elegibles quan la regla ho estableixi, arrodonir a cèntims i assignar el residu de manera determinista. Confirmar política amb la comunitat abans de producció. Tests de totals, exempcions, canvis de titularitat i rectificacions.

## Importació assistida d'extractes bancaris

CSV, Excel (.xlsx) i revisió persistent implementats (ADR 0016/0017/0019). L'usuari confirma EUR,
amb un màxim de dos decimals sense arrodoniment. Despeses agrupa registre manual,
categories, comptes de referència i extractes. La càrrega crea un lot per revisar,
mai despeses automàtiques. L'operador tria crear, vincular, ignorar o deixar pendent.

Es distingeixen mateix fitxer ja importat, vincles confirmats i possibles
coincidències amb despeses ja entrades. Data/import iguals no proven un duplicat;
es preserven càrrecs legítims repetits i es requereix confirmació davant de
coincidències. Reimportació i confirmació són idempotents, amb auditoria i
transaccions. La despesa i el pagament/conciliació són conceptes separats:
cap d'aquestes accions marca pagaments ni altera saldos.

Perfils de columnes reutilitzables per compte implementats (ADR 0018), amb
aplicació explícita i nova confirmació EUR per fitxer. Excel requereix triar el
full i valida dates/imports sense arrodoniment; les fórmules queden marcades
per revisar. Les despeses manuals vigents sense pagaments actius ni vincles
amb extractes es poden rectificar o anul·lar amb motiu i historial immutable
([ADR 0040](docs/adr/0040-rectificacions-despeses.md)). Els comptes
actuals són en EUR i sense IBAN. Tresoreria separa el saldo confirmat, el net
conciliat posterior, la data de l’últim moviment vàlid i l’instant de l’última
importació ([ADR 0038](docs/adr/0038-tresoreria.md)).

La conciliació manual permet assignar ingressos a rebuts i càrrecs a
despeses, amb pagaments parcials i agrupats, historial i anul·lació amb motiu
(ADR 0033 i 0036). Les devolucions es gestionen per separat (ADR 0035).

Els abonaments de proveïdors vinculats a ingressos d’extracte es poden assignar a factures pagades. Es registren amb la data de l’ingrés i es distingeixen els ajustos d’exercicis anteriors ([ADR 0049](docs/adr/0049-abonaments-proveidors.md)).

Els imports d’extracte que no corresponen a rebuts es poden classificar manualment
com a altres ingressos, amb motiu, confirmació i historial. Comparteixen disponible
amb cobraments i abonaments de proveïdors. Es mostren separats al tancament i a
l’exportació anual ([ADR 0055](docs/adr/0055-altres-ingressos.md)).

## Traçabilitat econòmica

Cada operació econòmica nova ha de poder-se reconstruir des de l’informe fins al registre d’origen, amb comunitat, autor, instant i historial de canvis. L’[ADR 0047](docs/adr/0047-tracabilitat-economica.md) defineix els controls vigents i les proves exigibles per al tancament anual. La confirmació d’un saldo bancari no tanca l’exercici.

## Consulta de despeses registrades

Resum per període i concepte amb total exacte del conjunt filtrat, ordenació,
paginació i exportació CSV de fins a 5.000 registres (ADR 0020). Administració
local, sense canvis al registre. La consulta no incorpora regles de pagament,
repartiment o conciliació. Dates inclusives i imports exactes en EUR.

## SEPA
Flux: quota/derrama → rebut → lot de cobrament → fitxer bancari → presentació manual al banc → conciliació i devolucions. Inicialment no cal connexió bancària directa.
- El pilot utilitza BBVA Empreses i pren com a referència el Quadern 19-14 en XML `pain.008.001.08`, SEPA CORE en EUR. Vegeu [ADR 0053](docs/adr/0053-remeses-sepa-pilot-bbva.md).
- Mandat: referència, creditor, deutor, IBAN, data de signatura, esquema, estat, document acreditatiu i historial.
- Validar mandats i imports, duplicats, dates, identificador de creditor i format bancari. Confirmar versió pain.008 i requisits del banc abans de generar fitxers reals.
- Generador natiu compartit per entitats amb comptes espanyols i format CORE compatible. Les autoritzacions depenen del compte. Implementació darrere del contracte `ISepaFileGenerator`. Qualsevol integració futura amb un proveïdor s’avaluarà segons cost, privacitat i compatibilitat.
- Estats proposats del lot: Draft, Validated, Generated, Downloaded, Submitted, Completed, Cancelled. Generació immutable amb hash i snapshot; rectificar amb un nou lot. Descarregar no equival a presentar, presentar no equival a cobrar. Estat individual de rebut i resultat bancari separats. Evitar dobles càrrecs.

## Pilot: estatuts del carrer del Teatre 8
Font: document aportat «v.3 ESTATUTS CP8 MODIFICATS(1).pdf», articles 2–11. Dades de configuració del pilot, no normes globals ni verificació de vigència jurídica.

| Finca | Coeficient |
|---|---:|
| Local 1 | 17,17% |
| Local 2 | 11,40% |
| 1r 1a | 11,72% |
| 1r 2a | 12,09% |
| 2n 1a | 11,72% |
| 2n 2a | 12,09% |
| 3r 1a | 11,72% |
| 3r 2a | 12,09% |
| Total | 100,00% |

- Art. 3: sis terrats d'ús privatiu tenen consideració d'element comú.
- Art. 4: fons de reserva del 12% del pressupost ordinari.
- Art. 5: pòlissa de responsabilitat civil de l'edifici.
- Art. 6: Junta, President, Vicepresident, Secretari i Administrador. Càrrecs d'un any; presidència rotatòria si no hi ha voluntaris; secretari per votació; vicepresident següent en el torn.
- Art. 7: assistència personal o representada, representant de copropietaris pro indivís i particularitats de l'usdefruit.
- Art. 8–9: convocatòria amb lloc, data, hores, assumptes i propietaris amb deutes vençuts. El document preveu primera i segona convocatòria separades per mitja hora, i terminis de 8 dies per ordinària i 4 per extraordinària. Preveu notificació per correu electrònic. No reproduïm les adreces personals.
- Art. 10: locals exempts de gas, electricitat, aigua i ascensor; resta de despeses segons coeficient.
- Art. 11: compte titularitat de la comunitat; president i secretari únics legitimats per retirar diners. Això no implica necessàriament signatura mancomunada ni permisos informàtics idèntics.

El document conté referències tant a la LPH com al Codi civil de Catalunya. Abans d'automatitzar convocatòries, majories, votacions, morositat o altres efectes jurídics, validar la normativa catalana vigent i els estatuts aplicables. No donar per vàlides automàticament totes les clàusules del PDF.

## Experiència d'usuari
Interfície responsive amb menú lateral, selector de comunitat, taules filtrables, estats clars i formularis accessibles. ZardUI és la base obligatòria dels components, amb tema semàntic complet i validació visual en escriptori i mòbil segons ADR 0008. El tema actual és neutral; la identitat de marca final continua pendent de definir. Idioma inicial català. PWA i eventual app Capacitor amb la mateixa API. Accessibilitat i ús mòbil des del primer dia.

## Infraestructura proposada
VPS Linux, Docker Compose, Caddy, frontend Angular estàtic, API ASP.NET Core i PostgreSQL privat. Documents en emmagatzematge privat, preferiblement S3 compatible quan calgui. Entorns separats, CI amb build/tests, migracions controlades i backups externs. Proveïdor, domini, correu transaccional i pressupost pendents de decidir.

Hi ha un [laboratori local de desplegament](docs/DESPLEGAMENT-LOCAL.md)
amb còpia xifrada i restauració assajades amb dades fictícies. Coolify
continua com a opció de servidor. L'[ADR 0056](docs/adr/0056-preparacio-desplegament-i-rag.md)
conserva l'ampliació futura a LLM amb RAG sense activar-ne serveis ara.

## Fora de l'MVP
OCR/IA, actes automàtiques, conciliació intel·ligent, connexió bancària directa, votació remota amb efectes jurídics, app nativa i comercialització. No comprometre aquestes funcionalitats fins a validar el pilot.

## Portal del propietari · abast confirmat

El 5 de desembre de 2026 l'usuari confirma que els propietaris poden tenir
un compte convidat per consultar les seves dades i rebuts, reportar i seguir
incidències, consultar calendari i actes i confirmar assistència a juntes.

La fitxa de persona i el compte són conceptes separats. El vincle verificat
entre compte, persona i comunitat delimitarà l'accés. Un compte pot consultar
les comunitats i finques a les quals tingui dret. Les dades d'altres persones
es mantenen restringides segons els permisos confirmats. La consulta pròpia
i les autoritzacions s'implementaran i provaran al servidor.

La confirmació d'assistència es gestionarà com a operació del mòdul de juntes.
Els criteris jurídics de convocatòries, representació i votació continuen
subjectes a la validació prevista al projecte.

## Usuaris de comunitat · criteri confirmat el 8 de desembre

Persona pot existir sense usuari. No existeix usuari de comunitat sense una
persona ja creada a la mateixa comunitat. Un vincle per persona i per compte
dins de cada comunitat; un compte pot tenir vincles a diverses comunitats.
El correu de contacte no crea ni vincula automàticament cap compte.

Cada comunitat gestiona els seus accessos des d'Usuaris: invitació vinculada a
persona, consulta, revocació i activació/desactivació amb historial. La baixa
preserva persona, titularitats i altres comunitats. Administradors de plataforma
separats: segons ADR 0024 administren totes les comunitats sense crear-se
cap persona ni pertinença local fictícia. Només administradors globals poden
nomenar o retirar administradors de comunitat des del catàleg global. La gestió
local no pot modificar rols ni desactivar administradors. Vegeu ADR 0021.

## Incidències i professionals · abast confirmat

L'usuari confirma una secció de gestió d'incidències de tipus tiquet.
Cada tiquet conserva la descripció, l'estat i l'historial de seguiment.
Els propietaris poden reportar incidències i seguir-ne l'evolució segons
els permisos del portal. Els administradors gestionen les incidències
de la seva comunitat.

La comunitat disposa d'una agenda de contactes de professionals, amb la
possibilitat de marcar el contacte preferit. La preferència forma part de
la configuració de la comunitat. La cardinalitat i el criteri de preferència
general o per especialitat es concretaran en preparar aquest flux.

Les fotos i el seguiment previstos al mòdul d'incidències es gestionen amb
autorització. Els contactes i tiquets es mantenen aïllats per comunitat.
L'enviament d'avisos o de dades a un professional requereix un flux explícit
amb els permisos i la configuració d'integració corresponents.

## Model de coeficients · criteri confirmat

Model configurable per comunitat: percentatges (valor inicial) o pesos relatius.
Els percentatges hauran de sumar 100% abans del repartiment; els pesos es
normalitzaran entre els participants elegibles. Les regles de despesa són
independents: coeficients o parts iguals, finques participants i exempcions
explícites, amb vigència. El tipus local/habitatge no implica exempcions.
La configuració del model ja conserva revisions immediates amb motiu, actor
i instant UTC (ADR 0011). Els valors per finca ja conserven revisions, motiu,
autor i instant (ADR 0012). Fins a sis decimals sense arrodoniment, zero explícit
i valors pendents diferenciats. La revisió agregada està implementada (ADR 0013); els repartiments encara estan pendents.

La UI de gestió comparteix cerca, ordenació remota, densitat persistent
(compacta/estàndard/confort), mida de pàgina i navegació. Les quatre taules
actuals es componen amb Table i Pagination oficials ZardUI. Persones i Finques sempre es mostren com a taules, també en mòbil, amb
desplaçament horitzontal local quan calgui; no tenen una vista alternativa de targetes.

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

## Catàleg de categories de despesa

Despeses incorpora categories per comunitat amb nom únic, descripció opcional
i historial de nom/descripció, motiu, autor i instant. Administració local,
versions i escriptures transaccionals. Taula ZardUI en totes les amplades amb
cerca, ordre, densitat i paginació. Les categories preparen les regles per
conceptes com serveis comuns; encara no registren imports ni reparteixen diners.

L’administració global gestiona plantilles agrupades. Després de crear una
comunitat o des d’Economia → Despeses → Categories, es poden revisar i
importar plantilles o un fitxer Excel o CSV. Cada comunitat conserva còpies
independents. Es pot començar sense categories.

Al final de la fase 2, l’alta de comunitats noves incorporarà un assistent
obligatori a pantalla completa amb desament del progrés, passos opcionals i
resum abans de l'activació ([ADR 0042](docs/adr/0042-onboarding-i-categories.md)).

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

## Accés a configuració i accions amb icones · 7 de desembre de 2026

A petició de l'usuari, l'engranatge al costat del títol de les seccions locals
obre la configuració de la comunitat activa, amb els permisos locals existents.
No es mostra al catàleg global ni a la mateixa configuració. Les accions de
les files de totes les llistes passen a icones Lucide amb nom accessible i
title. Les accions primàries d'alta conserven text. Els tres punts verticals
es mouen de la barra superior a l'extrem dret de la capçalera de la taula;
el refresh es manté al peu. La capçalera es conserva durant les recàrregues
per mantenir menú i focus. Sense canvis de backend, permisos ni migracions.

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


## Càrrecs de junta · requisits del 8 de desembre de 2026

Panell propi dins Configuració de cada comunitat per definir càrrecs: president
obligatori i altres a criteri de la comunitat. Assignacions a persones amb o
sense compte, historial de titulars i renovacions sense sobreescriure el passat.
Cap càrrec concedeix automàticament permisos tècnics de l’app. Quan existeixin
els documents/actes, cada nomenament podrà apuntar a l’acta emmagatzemada que
l’aprova; aquesta integració queda explícitament pendent. Criteri confirmat:
titular únic per càrrec, acumulació per persona i esborrany fins confirmar president. Panell implementat amb versions completes
immutables i renovacions, sense modificar permisos de l’app. Vegeu ADR 0022.


## Revisió de continuïtat · 9 de desembre de 2026

Veïns unifica fitxes de persones, finques i accés digital opcional. Finques i
persones es poden arxivar/restaurar amb motiu i auditoria, sense esborrar històric
(ADR 0023). Els globals poden configurar una comunitat nova des de la UI sense
persona pròpia fictícia (ADR 0024); només ells nomenen administradors locals.
Cerca de persones en viu, sense accents/majúscules i amb paginació al servidor.

## Extractes com a font bancària · 12 de desembre de 2026

El pilot treballarà amb extractes CSV i Excel. Les categories desades per
emissor o concepte bancari es poden reomplir en preparar una despesa. Quan l’historial
és unívoc es pot mostrar una proposta. L’administrador confirma la incorporació.
El resum per període ha de servir de document per a l’assemblea ordinària,
amb els imports registrats agrupats per categoria.
