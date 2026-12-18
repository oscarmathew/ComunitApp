# Fase 2 · Guia d’implementació dels lots SEPA

**Calendari del pilot.** La primera remesa real es presentarà com a molt aviat el febrer de 2027. Fins aleshores, continuem amb desenvolupament, auditoria i simulacions amb dades fictícies, sense presentar remeses ni efectuar cobraments reals. L’arribada del febrer no autoritza la presentació. Cal completar les verificacions del pilot i obtenir autorització explícita.

## Encàrrec per a l’agent del PC

L’increment 5.4 completa el tancament manual. Reprèn el treball amb A1 i A2 de l’[auditoria SEPA](SEPA-AUDIT.md). Afegeix proves de regressió, resol les observacions mitjanes i continua amb la custòdia documental. Abans de fer servir dades reals, revisa les condicions del pilot de l’increment 4. Fes un canvi verificable per increment i deixa al final d’aquest document el commit de codi, les proves executades, els bloquejos i el següent pas. Abans de reprendre la feina, comprova el codi i el registre de continuïtat per evitar repetir canvis. Si una decisió del pilot està pendent, avança les parts independents. Consulta el responsable abans d’implementar regles noves sobre diners, permisos o relació amb el banc, tal com indica [AGENTS.md](../AGENTS.md).

1. Executa `git status -sb`, `git fetch origin main` i `git log -5 --oneline origin/main`. Conserva els canvis locals. Si treballes a main amb l’arbre net, actualitza amb `git merge --ff-only origin/main`. Comprova amb `git merge-base --is-ancestor c4fb827 HEAD` que tens la UI.
2. Llegeix [PROJECT.md](../PROJECT.md), [ROADMAP.md](../ROADMAP.md), [ADR 0053](adr/0053-remeses-sepa-pilot-bbva.md) i [README.md](../README.md). Per a Angular, consulta també [ZardUI](../frontend/src/app/shared/ZARDUI.md). Els noms d’endpoints i taules dels increments futurs són propostes. Ajusta’ls al codi que trobis.
3. Treballa amb dades fictícies, una base de proves dedicada i una clau de desenvolupament fora del repositori. No copiïs IBAN, documents, fitxers bancaris ni secrets del pilot als tests, registres o commits.

## Punt de partida verificat a main

| Commit | Funcionalitat disponible | On començar |
| --- | --- | --- |
| `0971ae8` | Generador CORE en EUR, XML pain.008.001.08. El BBVA va validar una mostra fictícia de dues ordres per 23,50 €. | [Contracte](../src/Application/Collections/ISepaFileGenerator.cs) i [generador](../src/Infrastructure/Collections/SepaCoreFileGenerator.cs) |
| `3077461` | Alta idempotent, consulta paginada per persona i revocació amb motiu. IBAN xifrat i resposta emmascarada. | [Servei](../src/Application/Collections/SepaMandateService.cs), [repositori](../src/Infrastructure/Collections/SepaMandateRepository.cs) i [protecció](../src/Infrastructure/Collections/SepaIbanProtection.cs) |
| `c4fb827` | Veïns → Mandats SEPA i Economia → Rebuts → Prepara un lot SEPA. | [UI de mandats](../frontend/src/app/sepa-mandates.ts), [UI de lots](../frontend/src/app/sepa-batch-preview.ts), [servei](../src/Application/Collections/SepaBatchPreviewService.cs) i [consulta](../src/Infrastructure/Collections/SepaBatchPreviewRepository.cs) |

Al punt de partida `c4fb827`, la consulta era `GET /api/communities/{community}/sepa-batches/preview?creditorIdentifier=…&from=…&to=…&collectionDate=…`. El perfil creditor de l’increment 2 permet omplir el creditor automàticament. El servidor consulta fins a 5.000 rebuts amb saldo positiu, usa el període inclusiu de venciments i exigeix cobrament a partir d’avui i del final del període. La UI invalida el resultat quan canvien els filtres.

Cada fila identifica el rebut amb tipus, finca i ID. El pagador prové de la titularitat de la versió vigent. El total suma el pendent de les files amb un mandat vigent únic per persona i creditor. Els codis `missing` i `ambiguous` permeten explicar els bloquejos. Des de l’increment 3 la revisió inclou la versió del rebut i el mandat. El recompte amb mandat vigent encara no acredita que el rebut es pugui enviar al banc. La consulta és de lectura i repetir-la no reserva rebuts.

## 1. Completar les proves de la previsualització

**Comença aquí sense esperar dades bancàries.** Separa els casos de lots de les proves d’alta i revocació quan comparteixis les fixtures. Parteix de [SepaMandatesHttpTests](../tests/Api.Tests/SepaMandatesHttpTests.cs), [AssessmentReceiptTests](../tests/Api.Tests/AssessmentReceiptTests.cs) i [MonthlyDuesTests](../tests/Api.Tests/MonthlyDuesTests.cs).

- Crea una quota i una derrama. Corregeix el pagador, anul·la i reemet una quota. Comprova que el mandat es busca per la persona de la titularitat correcta encara que dues persones tinguin noms semblants. Un rebut anul·lat desapareix i cada rebut vigent surt una vegada.
- Comprova el càlcul actual amb 100,00 € emesos i 60,00 € conciliats. La consulta mostra 40,00 € pendents. Amb el saldo liquidat, el rebut desapareix. Prova també una devolució i una anul·lació de devolució. Aquests casos descriuen el saldo, la política de tornar a cobrar es decideix abans de generar.
- Cobreix creditor diferent, dos mandats actius, revocació, període buit, límits inclusius, canvi de dia a Europe/Madrid, 5.000 i 5.001 files. Verifica que el límit retorna un error explícit sense totals parcials. Reutilitza les proves existents de permisos, aïllament i IBAN emmascarat.
- A Angular prova el canvi de comunitat durant una petició, resposta tardana, reintent després d’un error, paginació i neteja de l’IBAN en cancel·lar. Comprova que una resposta antiga no substitueix el resultat nou.

**Fet quan** les proves amb PostgreSQL demostrin la identitat, el saldo i els bloquejos de cada fila i la UI descarti dades obsoletes. Documenta qualsevol divergència abans de canviar el criteri financer.

**Estat: fet a `4c0d6d7`.** Les proves són a [SepaBatchPreviewTests](../tests/Api.Tests/SepaBatchPreviewTests.cs), [sepa-batch-preview.spec.ts](../frontend/src/app/sepa-batch-preview.spec.ts) i [sepa-mandates.spec.ts](../frontend/src/app/sepa-mandates.spec.ts). No s’ha canviat cap criteri financer. Observacions per als increments següents:

- Una devolució registrada torna a mostrar el rebut amb el pendent retornat i un mandat vigent. Per tant, compta com a llest. **Decisió del responsable (17/12/2026):** un rebut retornat no es torna a cobrar automàticament. Cal donar temps a esbrinar el motiu i permetre tornar-lo a emetre manualment. Cal adaptar la previsualització abans de desar lots. **Fet a `faa748e`:** el rebut surt com a «Retornat, pendent de revisar», amb el motiu, fora del total, fins que l’administració hi registra una nota. Si la devolució s’anul·la, la nota deixa de comptar i tornar-la a enviar respon 404 (`28e7fdd`).
- Un mandat signat després d’avui a la zona de la comunitat surt com a `missing` fins al dia de signatura. El canvi de dia a Europe/Madrid afecta alhora aquest criteri i la data mínima de cobrament.
- La prova de 5.000 files insereix les derrames amb SQL només per rendiment. La consulta de producció no s’ha modificat.
- La correcció del pagador canvia el mandat i la terminació de l’IBAN de la fila. Persones amb noms semblants no comparteixen mandat.

## 2. Configurar el creditor i el compte de cobrament

- Revisa el model BankAccount i la configuració de quotes. Confirma si la comunitat necessita més d’un perfil de cobrament i què cal fer amb rebuts associats a comptes diferents. Els comptes de tresoreria actuals no contenen l’IBAN. Evita duplicar comptes per afegir-hi dades SEPA.
- Proposa un perfil versionat amb comunitat, compte vinculat, nom i identificador del creditor, nom i identificador del presentador, IBAN creditor protegit, terminació visible, versió, actor i instant UTC. Valida pertinença del compte amb clau composta. Registra canvis sense guardar secrets als logs.
- Implementa lectura i escriptura sota `/api/communities/{community}/sepa-settings` amb DTO explícit, autorització d’administració, CSRF, control de versió i `no-store`. Reutilitza SpanishSepaData i les restriccions del generador. Separa el context criptogràfic del compte del dels mandats. En editar, diferencia conservar l’IBAN existent de substituir-lo.
- A Configuració de comunitat mostra el perfil emmascarat. A Rebuts recupera el creditor configurat al servidor. Mostra una acció per completar la configuració pendent. Conserva la consulta manual mentre calgui compatibilitat amb el client actual. Una operació de desament ha de comprovar el perfil vigent al servidor.
- Prova accés aliè, compte d’una altra comunitat, identificadors incorrectes, clau absent, edició concurrent, canvi de compte i lectura amb IBAN emmascarat. Inclou migració EF, índexs i proves d’actualització des de la migració SepaMandates.

**Fet quan** el perfil es pugui desar, recuperar i emprar en previsualitzar, i el client només rebi la terminació del compte.

**Estat: fet a `946048f` (API) i `9bfd2fb` (UI).** El perfil és a [SepaCreditorProfile](../src/Domain/Banking/SepaCreditorProfile.cs), [SepaSettingsService](../src/Application/Collections/SepaSettingsService.cs), [SepaSettingsRepository](../src/Infrastructure/Collections/SepaSettingsRepository.cs) i [sepa-settings.ts](../frontend/src/app/sepa-settings.ts). Les proves són a [SepaSettingsHttpTests](../tests/Api.Tests/SepaSettingsHttpTests.cs), [sepa-settings.spec.ts](../frontend/src/app/sepa-settings.spec.ts) i [sepa-batch-preview.spec.ts](../frontend/src/app/sepa-batch-preview.spec.ts). Decisions de treball, confirmades pel responsable el 17/12/2026 (vegeu l’[ADR 0053](adr/0053-remeses-sepa-pilot-bbva.md)):

- Un sol perfil vigent per comunitat, versionat i només d’addició. Cada desament crea una versió amb actor i instant UTC i conserva les anteriors. Reintentar el mateix contingut retorna la versió vigent només si és la que hauria creat aquella petició (la mateixa o la següent a l’esperada). Si s’ha omès l’IBAN, el compte i l’IBAN xifrat han de coincidir amb la versió esperada. Qualsevol altra versió esperada dona conflicte, també quan una pestanya antiga envia el mateix nom després que un altre administrador hagi canviat l’IBAN (`28e7fdd`).
- El perfil apunta a un compte de tresoreria existent de la mateixa comunitat amb clau composta. No es duplica el compte. L’IBAN creditor es xifra amb un context propi lligat a comunitat i compte, separat del dels mandats. Només es pot conservar l’IBAN si no canvia el compte. En canviar el compte al formulari, l’IBAN escrit s’esborra i s’ha de tornar a introduir (`28e7fdd`). Sense clau de xifrat, el desament falla sense deixar dades.
- Només per a l’entitat 0182 es rebutgen les oficines creditores 0000 i 9999. Els noms admeten fins a 70 caràcters i es normalitzen en generar. Es desen en forma Unicode NFC i el text desat també ha de cabre en 70 caràcters, no només el text sense accents del fitxer (`28e7fdd`). El presentador és opcional, però cal indicar nom i identificador alhora.
- Rebuts mostra el creditor configurat i n’omple l’identificador sense trepitjar el que s’hagi escrit. Si falta, ofereix anar a Configuració → Remeses SEPA. La consulta manual es manté per compatibilitat. Desar el lot haurà de comprovar el perfil vigent al servidor (increment 3).
- Revisió visual a Chromium amb API simulada, 1366×900 i 390×844: avís de perfil pendent, navegació a la configuració, alta, edició conservant l’IBAN i emplenament a Rebuts. Sense desbordaments ni controls fora de pantalla. El botó de tancar del modal compartit fa 28 px, cosa preexistent. No s’ha provat amb l’API local i PostgreSQL perquè la base de desenvolupament no estava en marxa. Les proves d’API cobreixen aquest flux amb PostgreSQL real.
- **Compte preferit (`94f347d`).** Economia → Comptes mostra una estrella per marcar un únic compte preferit per comunitat. Un índex únic parcial ho garanteix a la base de dades. La configuració SEPA el proposa quan encara no hi ha perfil i el marca a la llista. Els contactes preferits fan servir la mateixa estrella. També s’ha recuperat l’ajuda «Si no indiques presentador, el fitxer usarà les dades del creditor». Proves a [BankAccountPreferenceHttpTests](../tests/Api.Tests/BankAccountPreferenceHttpTests.cs) i als specs d’`expense-workspace`, `sepa-settings` i `contact-list`.

## 3. Desar, revisar i cancel·lar un esborrany

**Decisions del responsable (17/12/2026).** El rebut es reserva en desar l’esborrany. Cancel·lar abans de generar el fitxer l’allibera de seguida. Després de generar, només s’allibera amb una acció manual amb motiu. Una devolució l’allibera, però el rebut queda «Retornat, pendent de revisar» fins que l’administració el marqui com a cobrable amb una nota. Un canvi de pagament dins d’un esborrany obliga a revisar el lot. Cada lot desa una còpia del perfil, la versió, el creditor i el compte. Es podran admetre comptes diferents per rebut o derrama, amb el compte preferit com a valor per defecte. Tots els rebuts a punt surten marcats i se’n pot desmarcar qualsevol; el desmarcat continua pendent. Un rebut pagat en part es cobra només per l’import pendent i es marca «Parcialment cobrat». Conserva els bloquejos per absència o ambigüitat del mandat fins que es defineixi com resoldre’ls.

1. Extreu la consulta de candidats perquè previsualització i escriptura comparteixin les mateixes regles. La consulta actual obre una transacció pròpia. Permet cridar el nucli dins de la transacció de desament sense niar transaccions. Afegeix versió del rebut, ID del mandat únic i versió del perfil a la revisió. Mantén els imports com a cadenes decimals a l’API i decimal a C#.
2. Proposa capçalera de lot amb comunitat, ID, requestId, perfil i versió, període, data de cobrament, estat, versió, actor i instant. Per línia conserva comunitat, lot, tipus, finca, rebut, versió, pagador, mandat i import revisat. Mantén les claus compostes de comunitat i comprova les dues fonts de rebuts. Afegeix historial d’esdeveniments i una restricció única per reserva activa sobre comunitat, tipus, finca i rebut, independent de la versió.
3. Implementa `POST /sepa-batches`, `GET /sepa-batches`, `GET /sepa-batches/{id}` i `POST /sepa-batches/{id}/cancellations` sota la comunitat. Usa BaseController, ExecuteWriteAsync, ProblemDetails i la política d’administració. En una transacció, pren el bloqueig financer de comunitat, torna a comprovar permisos, rellegeix candidats i contrasta la selecció revisada. Calcula total i recompte al servidor. Rebutja duplicats, lots buits i canvis de saldo, mandat, pagador o perfil. Retorna conflicte i obliga a revisar, sense desar un subconjunt silenciosament.
4. Si es perd la resposta, el mateix requestId, actor i contingut han de recuperar el mateix lot. Un contingut diferent amb la mateixa clau dona conflicte. Conserva la clau a Angular fins que canviï la petició. En cancel·lar exigeix motiu, versió vigent i estat permès. Conserva les línies i la traça.
5. A Economia → Rebuts afegeix confirmació amb data, creditor, compte emmascarat, ordres, import i exclosos. Mostra llista i detall recuperables després de recarregar. Invalida la revisió davant de canvis. Explica els bloquejos en català amb textos extraïbles.

**Estat del pas 1: fet a `7b3e311`.** [SepaBatchCandidates](../src/Infrastructure/Collections/SepaBatchCandidates.cs) conté les regles de candidats i no obre cap transacció. La previsualització el crida dins d’una transacció de lectura repetible, i el desament el podrà cridar després de prendre el bloqueig financer. Cada fila inclou `version` i `mandateId`; aquest darrer només quan hi ha un mandat vigent únic. La resposta inclou `profileVersion` si el creditor consultat coincideix amb el perfil vigent; si s’introdueix a mà, és nul. El total es calcula en decimal a C# amb les mateixes files a punt. Els bloquejos per mandat absent o ambigu es mantenen.

**Estat del pas 2: fet a `9729274`.** La migració [SepaBatches](../src/Infrastructure/Migrations/20261217140000_SepaBatches.cs) crea `sepa_batches`, `sepa_batch_lines` i `sepa_batch_events`. La capçalera és immutable i desa requestId, hash de la petició, versió del perfil creditor, període, data de cobrament, actor i instant. No copia les dades del creditor perquè cada versió del perfil ja és immutable. Cada línia desa finca, rebut ordinari o derrama, versió del rebut, pagador, mandat i import, amb claus compostes de comunitat. Dos índexs únics parcials admeten una sola reserva activa per rebut, sigui quina sigui la versió. Una línia només pot canviar una vegada, per alliberar-la; la resta és immutable. L’estat (`Draft` o `Cancelled`) i la versió surten de l’historial d’esdeveniments, que només admet addicions, a la vista `sepa_batch_states`. El recompte i el total no es desen: es calculen a partir de les línies. [SepaBatchSchemaTests](../tests/Api.Tests/SepaBatchSchemaTests.cs) ho prova amb PostgreSQL, incloses dues connexions simultànies pel mateix rebut.

**Estat dels passos 3 i 4: fets a `a4cb9a3`.** [SepaBatchService](../src/Application/Collections/SepaBatchService.cs) valida la petició i [SepaBatchRepository](../src/Infrastructure/Collections/SepaBatchRepository.cs) desa, llista, consulta i cancel·la els esborranys des de [SepaBatchesController](../src/Api/SepaBatchesController.cs). Només hi accedeixen els administradors de la comunitat; la resta rep 404. En desar, dins d’una transacció amb el bloqueig financer, es rellegeixen els candidats i el perfil vigent. Cada línia ha de coincidir amb un candidat sense bloqueig, amb la mateixa versió, mandat, import i pagador. Si alguna cosa no coincideix, es retorna conflicte i no es desa res; desmarcar rebuts sí que es permet. El mateix requestId amb el mateix actor i contingut retorna el lot desat, fins i tot passada la data de cobrament; amb un contingut diferent dona conflicte. La cancel·lació exigeix motiu i la versió vigent, allibera les línies i conserva la traça; repetir-la amb el mateix motiu retorna el mateix resultat. La previsualització mostra «En un lot desat» als rebuts reservats. El detall indica a cada línia si s’ha alliberat o si el rebut ha canviat després de desar (saldo, versió o mandat revocat). Desar no modifica el saldo cobrat. Les proves són a [SepaBatchSaveTests](../tests/Api.Tests/SepaBatchSaveTests.cs) i [sepa-batch-preview.spec.ts](../frontend/src/app/sepa-batch-preview.spec.ts). Queda el pas 5: confirmació, llista i detall a Angular, i conservar el requestId fins que canviï la petició.

**Estat del pas 5: fet a `90eb1b8`.** A Economia → Rebuts → Prepara un lot SEPA, els rebuts a punt surten marcats i se’n pot desmarcar qualsevol. El resum mostra els seleccionats i el total. «Desa l’esborrany del lot» només s’activa si el creditor revisat és el perfil vigent; si s’ha introduït a mà, cal configurar-lo primer. La confirmació mostra data de cobrament, creditor, compte emmascarat, ordres, import i rebuts exclosos amb el motiu (bloqueig o desmarcat). Angular conserva el requestId mentre el contingut no canvia, de manera que un reintent recupera el mateix lot; si canvia la selecció o el període, en genera un de nou. Davant d’un conflicte descarta la revisió i demana tornar a previsualitzar; no desa res. Rebuts té ara dues vistes, «Rebuts emesos» i «Lots SEPA»: [SepaBatches](../frontend/src/app/sepa-batches.ts) mostra la llista i el detall a `view=sepa-batches&record=<id>`, que es recuperen després de recarregar. El detall avisa si algun rebut ha canviat després de desar i permet cancel·lar l’esborrany amb motiu; si la versió ha canviat, el recarrega. Els rebuts reservats de la previsualització enllacen amb el seu lot. Les proves són a [sepa-batches.spec.ts](../frontend/src/app/sepa-batches.spec.ts), [sepa-batch-preview.spec.ts](../frontend/src/app/sepa-batch-preview.spec.ts) i [expense-workspace.spec.ts](../frontend/src/app/expense-workspace.spec.ts). Amb aquest pas l’increment 3 queda complet.

**Fet quan** dues peticions simultànies des de connexions diferents pel mateix rebut produeixin una única reserva. Verifica reintent idempotent, cancel·lació, revocació entre consulta i desament i error a mitja operació sense capçalera ni línies orfes. Desar un lot no modifica el saldo cobrat.

## 4. Validar, generar i descarregar el fitxer immutable

**4.2 implementat.** Aplica la migració `20261217170000_SepaFiles` abans de consultar lots. Conserva la clau SEPA també per recuperar els XML. Des del detall, revisa els conceptes de totes les pàgines i confirma la verificació dels mandats. La confirmació queda vinculada a totes les línies del lot amb actor i instant. No hi ha una marca permanent de verificació per mandat.

- `POST /api/communities/{community}/sepa-batches/{id}/generation` rep `version`, `mandatesVerified` i `concepts` en l’ordre del detall. Retorna el detall i el SHA-256. Els reintents no regeneren l’XML.
- `POST .../{id}/downloads` requereix CSRF, revalida el lot, comprova la integritat, registra cada lliurament i retorna l’XML sense memòria cau. Recarrega la versió abans de cancel·lar.
- `POST .../{id}/cancellations` exigeix també `confirmedNotUploaded: true` després de generar. L’operador ha de comprovar-ho al banc del compte de cobrament. Encara no hi ha sincronització bancària.

**Estat de la lectura de l’IBAN: fet a `7812999`.** [SepaIbanProtection](../src/Infrastructure/Collections/SepaIbanProtection.cs) ofereix `Reveal` per als mandats i `RevealCreditorAccount` per al compte creditor. Fan servir el mateix sobre v1 i el mateix context que `Protect`, de manera que llegeixen els IBAN ja desats sense migrar res. Si el context (comunitat, mandat o compte), la clau o el sobre no corresponen, falla amb `CryptographicException` sense incloure l’IBAN al missatge. Sense clau, falla amb `InvalidOperationException`. També rebutja un text desxifrat que no sigui un IBAN espanyol vàlid. Només el podrà cridar la generació del fitxer. Les proves són a [SepaIbanProtectionTests](../tests/Api.Tests/SepaIbanProtectionTests.cs) i inclouen un sobre construït a part per verificar la compatibilitat del format.

**Decisions confirmades pel responsable (17/12/2026).** El presentador és la mateixa comunitat i el fitxer usa les dades del creditor.

- **Seqüència.** RCUR per defecte per als mandats recurrents, també en el primer cobrament (el Rulebook 9.0 de l’EPC fa FRST opcional). Les derrames poden usar RCUR si les cobreix el mandat recurrent. Cal mantenir la compatibilitat tècnica amb FRST, FNAL i OOFF. Abans de la primera remesa real s’ha de verificar la compatibilitat amb el banc receptor.
- **Concepte.** Es genera automàticament, amb 140 caràcters com a màxim i només amb els caràcters que admet el generador SEPA. Usa el període del rebut, conserva sempre la identificació de la finca i evita dades personals innecessàries. Exemples: «Quota febrer 2027 - 1r 1a», «Derrama rehabilitacio facana - 1r 1a», «Quota febrer 2027 - Pagament parcial - 1r 1a». El concepte definitiu es mostra abans de generar el fitxer.
- **Mandats de la gestoria.** Abans del primer cobrament real cal verificar la referència original, la data de signatura, l’identificador del creditor, el titular i l’IBAN, i l’evidència documental i la vigència. Es registra qui ha verificat el mandat i quan. Si no es pot acreditar, el cobrament queda bloquejat fins que hi hagi un mandat nou.
- **Revocació posterior a la generació.**
  - Fitxer generat: se’n bloqueja la descàrrega si es detecta un mandat revocat.
  - Fitxer descarregat però pendent de pujar: s’avisa que el fitxer queda invalidat i cal confirmar que no s’ha presentat abans d’alliberar les reserves.
  - Fitxer pujat al banc: la incidència es gestiona amb l’entitat, també quan falten autoritzacions.
  - Sempre es conserven l’historial, el fitxer original protegit, el hash i el motiu de cancel·lació.
- **Condicions tècniques.**
  - Corregir les incidències de l’última auditoria abans d’habilitar la generació.
  - Revalidar permisos, saldos, mandats, perfil creditor, devolucions i reserves.
  - Generació immutable i idempotent.
  - SHA-256 i auditoria de cada descàrrega.
  - Estats separats per a generació, descàrrega, pujada, presentació confirmada i cobrament.
  - Actualitzar ADR 0053, ROADMAP.md i aquest document.

**Correccions de l’auditoria de `06a57d7`**

- **Revocació de permisos durant el desament.** [SepaBatchRepository](../src/Infrastructure/Collections/SepaBatchRepository.cs) pren primer el bloqueig d’accés de la comunitat (`CommunityUserRepository.LockAsync`, el mateix que usen els canvis de permisos) i després `FinancialPersistence.LockAsync`, tant per desar com per cancel·lar. Cap altre codi pren els dos bloquejos en ordre invers. Si el detall final falla, no es fa `CommitAsync` i la transacció es desfà.
- **Precisió dels totals.** `EuroMoney.Total` suma en cèntims amb `BigInteger`, perquè 5.000 imports a prop de 1e26 superen el rang de `decimal`. L’usen la previsualització i el detall. La llista fa la suma a PostgreSQL i la retorna com a text `numeric(1000,2)`.
- **Detecció de canvis.** Una línia reservada també es marca si el titular té zero o més d’un mandat vigent, o un de diferent del reservat, o si hi ha una devolució pendent de revisar, encara que el saldo coincideixi. El detall inclou `ProfileChanged` quan el perfil creditor vigent és més nou que el del lot. Angular mostra un avís nou a [sepa-batches.html](../frontend/src/app/sepa-batches.html).
- **Proves noves a [SepaBatchSaveTests](../tests/Api.Tests/SepaBatchSaveTests.cs):**
  - revocació concurrent que reté el bloqueig d’accés, per a desar i per a cancel·lar;
  - rollback quan el permís es perd dins de la mateixa transacció;
  - segon mandat, devolució pendent amb el saldo restituït i perfil nou;
  - totals exactes amb 1.000 rebuts de 99.999.999.999.999.999.999.999.999,99.
  - També hi ha una prova nova a `sepa-batches.spec.ts` per a l’avís del perfil.

La prova de mutació en una còpia separada ha detectat que un commit incondicional deixa dues reserves actives si es perd el permís. Es conserva el commit condicional.

**Text admissible al fitxer (auditoria integral, troballes 1 i 2)**

- `SpanishSepaData.NormalizeText` translitera els caràcters habituals abans de treure accents. La regla s’aplica també als noms del creditor i del presentador. El responsable ho va confirmar el 17/12/2026.
  - «·» passa a «.», i «ŀ» i «Ŀ» passen a «l.» i «L.».
  - «&» passa a «i».
  - «’» i «‘» passen a «'».
  - «º» i «ª» passen a «o» i «a».
- Els candidats tenen dos bloquejos nous, `payerName` i `concept`, que s’apliquen a la previsualització i al desament.
  - `payerName`: el nom normalitzat supera els 70 caràcters o conserva símbols com «€».
  - `concept`: el concepte no es pot construir.
  - Ara un sol rebut ja no fa fallar la generació de tot el lot.
- El detall exposa `debtorName`, que és el nom que s’escriurà a `Dbtr/Nm`. La generació l’exigeix a totes les línies. Angular indica per línia el nom que constarà al fitxer o l’error que impedeix generar-lo.

## 5. Registrar la presentació i conciliar

### 5.1 · Registre de presentació implementat

Aplica la migració `20261217190000_SepaBankEvents`. A Economia → Rebuts → Lots SEPA, obre el lot descarregat. Només després de pujar el fitxer al portal del banc, registra l’estat acreditat i les referències. No hi ha connexió amb el portal.

`POST /api/communities/{community}/sepa-batches/{id}/bank-events` rep `version`, `state`, `bankDate` (AAAA-MM-DD), `reference` (màxim 140) i `evidence` (localitzador del justificant, màxim 250). El detall torna `bankEvents` ordenats per versió. Els reintents idèntics de l’última operació pel mateix actor són idempotents. Un canvi concurrent retorna conflicte.

- Des de `Downloaded` es pot registrar `Uploaded`, `PendingApproval` o directament `Submitted` si ja hi ha confirmació. Des de `Uploaded` es pot indicar que falten autoritzacions o confirmar. Des de `PendingApproval` només es pot confirmar.
- La primera anotació bloqueja descàrregues i cancel·lacions locals. El perfil original queda vinculat al lot. Canviar de compte o revocar un mandat no impedeix documentar el que ja ha succeït al banc.
- Les signatures es gestionen fora de l’aplicació. El compte del pilot en requereix dues. No s’ha d’inferir la política de signatures pel nom de l’entitat.

### 5.2 · Resultats i conciliació per ordre

Aplica la migració `20261217200000_SepaOrderEvents`. Des del primer registre de pujada, el detall del lot inclou `items[].order` amb EndToEndId, saldo actual del rebut, imputacions candidates i historial versionat. L’estat del lot continua descrivint la presentació. El resultat de cada línia és independent.

1. Imputa l’abonament des de l’extracte amb el circuit de cobraments existent. Si és agrupat reparteix-lo entre els rebuts. A Lots SEPA → Revisa l’ordre, contrasta l’EndToEndId i la referència amb el justificant. Només s’ofereixen imputacions actives per l’import exacte de la línia, del compte original, mateix rebut i finca, registrades des de la creació del lot i amb data d’extracte a partir del primer fet bancari. Un parcial no es vincula automàticament ni es combina amb altres parcials.
2. Amb presentació confirmada, vincula cada imputació. Si se n’anul·la una, rectifica el vincle i revisa la nova imputació. Cap acció del lot crea o desfà assentaments.
3. Per a rebuig o cancel·lació exigeix confirmació definitiva del banc, referència del justificant, motiu i validació manual de l’administrador. S’allibera només el rebut afectat.
4. Si el banc retorna una ordre, concilia el càrrec amb la imputació original a l’extracte. Revisa després la devolució a l’ordre vinculada. Autoritzar el recobrament grava la revisió i allibera la reserva. La resta de bloquejos continuen vigents.
5. Per corregir un resultat registra el motiu i la referència. L’ordre torna a pendent. Si hi ha una reserva activa en un altre lot, resol-la abans. Per anul·lar una devolució ja revisada, rectifica primer l’alliberament a l’ordre.

`POST /api/communities/{community}/sepa-batches/{batch}/orders/{endToEndId}/events` rep la versió de l’última anotació de la línia (0 inicial), `kind` (Matched, Rejected, Cancelled, Returned, Corrected), `evidence`, `reason`, `confirmed` i, quan correspon, `allocation` o `bankReturn`. El mateix reintent de l’última operació pel mateix actor recupera el detall. Les versions obsoletes donen conflicte.

### 5.3 · Resum i filtres implementats

A Economia → Rebuts → Lots SEPA, obre un lot amb registre bancari. El resum compta totes les ordres i suma els imports originals amb cèntims de precisió arbitrària. Cada botó filtra la taula abans de paginar. «Totes» restaura la vista completa.

- Pendents inclou les ordres sense resultat i les rectificades. Un saldo zero no acredita la conciliació.
- Cobrades exigeix una imputació vinculada i activa sense devolució vigent.
- Incidències agrupa rebutjos, cancel·lacions, devolucions pendents de revisió, devolucions revisades i imputacions anul·lades. Els botons per tipus desglossen el grup. No s’han de sumar de nou al total.
- El resum es recalcula després de desar un resultat. Per veure canvis registrats des d’un altre lloc, actualitza el detall.

### 5.4 · Tancament manual i revisió posterior

Aplica la migració `20261217210000_SepaClosures`. Cada lot amb un fet bancari té un estat de revisió propi a la llista i al detall. La presentació bancària es manté independent.

- **Ordres per resoldre** (`Open`). Hi ha ordres pendents, devolucions sense revisar o imputacions anul·lades.
- **A punt per tancar** (`Ready`). Totes les ordres estan conciliades, rebutjades definitivament, cancel·lades pel banc o retornades i revisades. Fins i tot una remesa totalment rebutjada es pot tancar. El saldo zero per si sol no ho permet.
- **Remesa tancada** (`Closed`). L’administrador ha confirmat la revisió de totes les ordres, incloses les ocultes pel filtre. Es conserven actor, instant i empremta de la revisió. No es modifica cap saldo, reserva ni estat de presentació.
- **Cal tornar a revisar** (`Review`). Un canvi posterior invalida la vigència del tancament sense esborrar-lo. Revisa els resultats i torna a confirmar quan estiguin resolts. Fins i tot si una devolució s’anul·la, el tancament anterior no es reactiva sol.

`POST /api/communities/{community}/sepa-batches/{batch}/closures` requereix CSRF, permisos d’administració, `confirmed: true` i la `revision` retornada a `closure` del detall. El servidor revalida amb els bloquejos d’accés i financer. Un reintent idèntic del mateix actor recupera el tancament. Si hi ha conflicte, recarrega i revisa el lot. La revisió es calcula en consultar el lot. Actualitza la pantalla per veure els canvis externs.

### Pendent abans de producció

- Repetir l’auditoria després de corregir A1 i A2. Completar les comprovacions pendents de l’[informe](SEPA-AUDIT.md) i repetir la devolució posterior al tancament.
- La custòdia privada del document acreditatiu és una tasca separada. Mantén la referència existent i defineix permisos, conservació i descàrrega privada abans de carregar documents reals. Qualsevol prova al portal o presentació real requereix autorització explícita.

## Verificació i relleu

Des de l’arrel, segueix el README per a .NET 10, Node 24 i PostgreSQL. Configura `COMUNITAPP_TEST_POSTGRES` només amb la base de proves dedicada. Si les proves PostgresFact queden omeses, la integració queda pendent. Per a l’alta local configura `Sepa__IbanEncryptionKey` amb 32 bytes aleatoris codificats en Base64 i conserva la clau fora de Git. Canviar-la sense migració impedeix llegir les dades anteriors.

```sh
dotnet test tests/Api.Tests -c Release --filter FullyQualifiedName~Sepa
dotnet test ComunitApp.slnx -c Release
git diff --check
cd frontend
npm ci
npm run build
npm test -- --watch=false
npm run ng -- extract-i18n
```

Verifica en Chromium els recorreguts de Veïns i Economia en escriptori i mòbil. Prova també amb l’API local i PostgreSQL. Al punt de partida es van superar 423 proves backend i 235 Angular. Angular va requerir repetir amb dos treballadors i 20 segons de límit per prova. El recorregut anterior en Chromium va usar respostes simulades. Aquests recomptes serveixen de referència històrica.

En acabar cada increment, actualitza ROADMAP.md i l’ADR si s’ha pres una decisió. Registra aquí el resultat amb aquest format.

| Increment i commit | Proves superades, fallides o omeses | Decisions pendents | Següent acció |
| --- | --- | --- | --- |
| Base `c4fb827` | 423 backend i 235 Angular | Perfil creditor i política de reserves | Increment 1, proves de saldo i pagador |
| 1 · `4c0d6d7` | 426 backend (245 Application, 181 Api amb PostgreSQL) i 242 Angular; 0 fallides ni omeses. Build Angular, `extract-i18n` i `git diff --check` correctes. Sense canvis d’UI, no cal revisió visual | Perfil creditor, política de reserves i tornar a cobrar després d’una devolució | Increment 2. Revisar BankAccount i la configuració de quotes i proposar el perfil creditor abans d’implementar-lo |
| 2 · `946048f`, `9bfd2fb` | 429 backend (245 Application, 184 Api amb PostgreSQL) i 251 Angular; 0 fallides ni omeses. Build Angular, `extract-i18n`, `has-pending-model-changes` i `git diff --check` correctes. Revisió a Chromium escriptori i mòbil amb API simulada | Confirmar un sol perfil per comunitat, rebuts de comptes diferents, presentador, tornar a cobrar després d’una devolució, i quan es reserva i s’allibera un rebut | Increment 3, quan el responsable resolgui les decisions prèvies. Mentrestant, extreure la consulta de candidats compartida sense canviar-ne el criteri |
| 2 · compte preferit `94f347d` | 430 backend (245 Application, 185 Api amb PostgreSQL) i 253 Angular; 0 fallides ni omeses. Build Angular, `extract-i18n`, `has-pending-model-changes` i `git diff --check` correctes. Revisió a Chromium amb API simulada a 1366×900 i 390×844 de Comptes, Contactes i Configuració SEPA: estrella de 32 px, estat `aria-pressed`, canvi de preferit i cap desbordament de pàgina | Seleccions parcials i saldos parcialment cobrats. Les decisions 1 a 5 ja estan resoltes a l’ADR 0053 | Bloqueig «Retornat, pendent de revisar» a la previsualització i acció «es pot tornar a cobrar» amb nota. Després, extreure la consulta de candidats compartida |
| Retornats · `faa748e` | 431 backend (245 Application, 186 Api amb PostgreSQL) i 255 Angular; 0 fallides ni omeses. Build Angular, `extract-i18n` (2.318 missatges) i `git diff --check` correctes. Migració manual `ReturnRecollections` sense canvis de model. Revisió a Chromium amb API simulada a 1366×900 i 390×844: insígnia, motiu, modal amb nota obligatòria, recàrrega del total i cap desbordament de pàgina | Seleccions parcials i saldos parcialment cobrats | Extreure la consulta de candidats compartida entre previsualització i desament. Després, increment 3 amb esborranys i reserves |
| Decisions de selecció · `1c25835` | 431 backend (245 Application, 186 Api amb PostgreSQL) i 256 Angular; 0 fallides ni omeses. Build Angular, `extract-i18n` (2.320 missatges) i `git diff --check` correctes. Revisió a Chromium amb API simulada a 1366×900 i 390×844: etiqueta «Parcialment cobrat» dins la cel·la i cap desbordament de pàgina | Cap per a l’increment 3. Queda obert com resoldre els bloquejos per mandat absent o ambigu | Extreure la consulta de candidats compartida. Després, increment 3: esborrany amb rebuts desmarcables, reserves i revisió en desar |
| 3.1 · `7b3e311` | 431 backend (245 Application, 186 Api amb PostgreSQL); 0 fallides ni omeses. `git diff --check` correcte. Sense canvis d’Angular ni d’UI | Com resoldre els mandats absents o ambigus (no bloqueja l’increment 3) | Increment 3.2: capçalera i línies del lot, reserva activa única i historial d’esdeveniments |
| Correccions de revisió · `28e7fdd` | 431 backend (245 Application, 186 Api amb PostgreSQL) i 257 Angular; 0 fallides ni omeses. Build Angular i `git diff --check` correctes. Les quatre proves noves fallen amb el codi anterior. Sense textos nous; el canvi d’UI només buida l’IBAN, no cal revisió visual | Com resoldre els mandats absents o ambigus (no bloqueja l’increment 3) | Increment 3.2: capçalera i línies del lot, reserva activa única i historial d’esdeveniments |
| 3.2 · `9729274` | 435 backend (245 Application, 190 Api amb PostgreSQL); 0 fallides ni omeses. `has-pending-model-changes` i `git diff --check` correctes. Les proves de reserva i immutabilitat fallen si es treu l’índex únic o la protecció de les línies. Sense canvis d’Angular ni d’UI | Com resoldre els mandats absents o ambigus (no bloqueja l’increment 3) | Increment 3.3: endpoints per desar, llistar, consultar i cancel·lar lots, amb idempotència i contrast amb la revisió |
| 3.3–3.4 · `a4cb9a3` | 439 backend (245 Application, 194 Api amb PostgreSQL) i 258 frontend; 0 fallides ni omeses. `ng build`, extracció i18n, `has-pending-model-changes` i `git diff --check` correctes. La prova de desament falla si no es contrasta la versió del rebut | Com resoldre els mandats absents o ambigus (no bloqueja l’increment 3) | Increment 3, pas 5: confirmació, llista i detall dels lots a Angular |
| 3.5 · `90eb1b8` | 439 backend (sense canvis) i 269 frontend; 0 fallides ni omeses. `ng build`, extracció i18n (2.403 missatges) i `git diff --check` correctes. Revisió a Chromium amb API simulada a 1366×900 i 390×844: previsualització, confirmació, desament, detall després de recarregar, cancel·lació i llista, sense desbordament de pàgina ni errors de consola | Com resoldre els mandats absents o ambigus. Abans de l’increment 4: seqüència de cada mandat (FRST, RCUR…), dades del presentador, concepte i mandats recuperats de la gestoria | Increment 4: validar, generar i descarregar el fitxer immutable, després de confirmar amb el responsable les decisions prèvies |
| 4.1 · `7812999` | 443 backend (245 Application, 198 Api amb PostgreSQL); 0 fallides ni omeses. `git diff --check` correcte. La prova del text desxifrat falla si es treu la validació de l’IBAN. Sense canvis d’Angular ni d’UI | Seqüència, concepte, mandats de la gestoria i revocació després de generar (propostes a l’increment 4) | Quan el responsable confirmi les propostes: esquema del fitxer generat (bytes protegits, SHA-256, versió de format, actor i instant) i revalidació en generar |
| Auditoria `06a57d7` i 4.2 · `0a134d8` | 448 backend (246 Application i 202 API amb PostgreSQL) i 271 Angular, cap fallida ni omesa. Suite completa i repetició d’Application i del circuit HTTP amb les comprovacions addicionals. Mutació detectada, build, i18n (2.416 missatges) i diff correctes. Chromium amb API simulada a 390 i 1.440 px. XML fictici de l’API (2 ordres, 210,00 €) vàlid contra ISO pain.008.001.08 i EPC CORE C2PSP 2025 v1.0. | Verificar RCUR al BBVA abans del pilot. La mostra nova no s’ha pujat al banc. | Increment 5. Documentar primer la pujada, la doble signatura i les transicions que mantenen les reserves. |
| 5.1 · `361f117` | 45 proves SEPA d’API amb PostgreSQL i 10 Angular del lot. Repetides les 10 de SepaBatchSaveTests amb canvi de perfil després de la descàrrega. Cap fallida ni omesa. Build, i18n (2.438 missatges), diff i Chromium amb API simulada (390 i 1.440 px) correctes. | Evidència d’ordres que ja no es poden executar i rectificacions auditades. | 5.2. Relacionar cada ordre amb el resultat bancari i la conciliació. |
| 5.2 · `e70e417` | 47 proves d’API amb PostgreSQL (filtre Sepa, Return o Collection) i 12 Angular del lot, cap fallida ni omesa. Build, i18n (2.476 missatges), diff i Chromium amb API simulada (390 i 1.440 px). Provat abonament agrupat de 210 €, parcial, retorn, reintent, rebuig i rectificació amb reserva concurrent. | El justificant es referencia sense adjuntar-lo. Cada imputació ha de coincidir exactament amb una ordre. | 5.3. Resum de resultats i filtre d’incidències. |
| 5.3 · `526773c` | 14 proves Angular de lots. Build de producció, i18n (2.490 missatges), diff i Chromium amb API simulada (390 i 1.440 px). Provat lot mixt de 32 ordres amb imports grans, incidències i filtre buit. Sense canvis al backend. | Regles de tancament manual i revisió posterior. | 5.4. Confirmar el circuit i documentar-lo a l’ADR abans d’implementar-lo. |
| 5.4 · `a18e13a` | 47 proves d’API amb PostgreSQL (Sepa, Return o Collection), 16 Angular del lot. Repetits els dos circuits HTTP després d’afegir la prova de rectificació d’una remesa rebutjada i l’índex de devolucions. Cap fallida ni omesa. Build, i18n (2.503 missatges), diff i Chromium amb API simulada (390 i 1.440 px). | Tancament independent del banc i la comptabilitat. | Auditoria integral i custòdia privada abans de producció. |
| Titular del mandat | 211 proves d’API amb PostgreSQL (una de perfils d’extracte, aliena al canvi, ha fallat per temps i passa en repetir-la) i 294 Angular (tres esperes esgotades sota càrrega, correctes en repetir-les). Proves noves: titular independent del pagador, mandat antic sense titular (`holder`), canvi verificat, reintent idempotent, versió obsoleta, historial, aïllament, mandat revocat, immutabilitat i bloqueig amb un fitxer generat o descarregat. Build i i18n (2.563 missatges) correctes. Revisió visual a Chromium amb API simulada (390 i 1.440 px): el desbordament horitzontal de la llista de mandats a mòbil i l’IBAN partit s’han corregit amb el commit de la fila següent. | Revisar el titular de tots els mandats existents amb el document signat abans del primer cobrament real. | Regularització auditada de les quotes A1 emeses per a un altre compte. |
| Regularització A1 | 215 proves d’API amb PostgreSQL (sis esperes esgotades sota càrrega, correctes en repetir-les) i 253 d’Application. 299 Angular (cinc esperes esgotades sota càrrega, correctes en repetir-les). Proves noves `ReceiptAccountTests`: canvi amb motiu i confirmació, reintent idempotent, versió obsoleta, historial amb el compte original, bloqueig per lot actiu i per cobrament parcial, conciliació al compte nou, exercici tancat (P4701), immutabilitat, aïllament, revocació durant l’escriptura i circuit HTTP. Angular: compte del creditor proposat, motiu i confirmació obligatoris, reintent amb la mateixa petició, fila bloquejada i historial. La primera versió de la vista feia esgotar el temps de la prova de 5.000 ordres; s’ha substituït per una consulta per clau primària. Build, i18n (2.600 missatges) i diff correctes. | Cap. | Configuració de terminis per perfil bancari (simulada, sense valors reals del BBVA). |
| Terminis per perfil bancari | 3 proves noves d’API amb PostgreSQL (`CollectionScheduleRepositoryTests`: versions consecutives i immutables, termini calculat, primera data possible, confirmació, aïllament, revocació i circuit HTTP amb CSRF, conflicte i validació) i 7 de domini (TARGET2, Pasqua, canvi d’hora i propietat sobre dos anys). Subconjunt SEPA, cobraments, rebuts, devolucions i migracions: 61 d’API, cap fallida. 260 d’Application. Angular: 4 proves del component nou, 2 de la previsualització (avís de simulació i fallada sense bloqueig) i 1 de configuració; 36 de les tres especificacions, cap fallida. i18n (2.654 missatges) i diff correctes. | Termini contractual i hora límit del BBVA per confirmar. Decidir si un lot fora de termini s’ha de bloquejar. Festius autonòmics i locals no inclosos. | Proves de regressió de les ordres 1–4 i revisió amb el banc. |
| Correccions A3, A4 i M4 | API completa amb PostgreSQL: 225 proves, cap fallida. 260 d’Application. Proves noves: `GenerationIsBoundToTheReviewedHolderAndKeepsTheDebtorWrittenToTheFile` (409 sense fitxer si el titular canvia després de la revisió, XML amb el titular nou revisat, instàntania immutable, reconstrucció de fitxers anteriors i bloqueig sense versió, detall històric després de cancel·lar i canviar el titular) i `ChangedContractualTermsDoNotInheritTheBankConfirmation`. El circuit de presentació comprova el deutor després de canviar el titular. Angular: 28 proves de lots i terminis (versions enviades, 409, referència esborrada en canviar termes). Build i i18n (2.657 missatges) correctes. | Revisar amb el banc si cal una confirmació nova quan només canvia el marge intern (ara no). | Revisió amb el banc i custòdia privada dels documents. |


### Contrast de reconstruccions antigues

La resposta del detall identifica `debtorReconstructed`. El nom reconstruït
es mostra com a tal. Abans de descarregar, el servidor contrasta cada deutor
reconstruït amb l’ordre de l’XML original desxifrat i verificat amb SHA-256.
Si hi ha discrepància retorna 409, sense crear un esdeveniment de descàrrega.

Verificació amb dades fictícies. 13 proves de SepaBatchSaveTests amb PostgreSQL,
22 proves Angular dels lots, build de producció, extracció i18n amb 2.658
missatges i revisió a Chromium a 1440 × 900 i 390 × 844. Cap fallida ni prova
omesa. Es prova explícitament una versió posterior del titular amb el mateix
instant que el fitxer, així com la reconstrucció correcta i la seva descàrrega.
