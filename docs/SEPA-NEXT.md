# Fase 2 · Guia d’implementació dels lots SEPA

## Encàrrec per a l’agent del PC

Comença per l’increment 1. Fes un canvi verificable per increment i deixa al final d’aquest document el commit de codi, les proves executades, els bloquejos i el següent pas. Abans de reprendre la feina, comprova el codi i el registre de continuïtat per evitar repetir canvis. Si una decisió del pilot està pendent, avança les parts independents. Consulta el responsable abans d’implementar regles noves sobre diners, permisos o relació amb el banc, tal com indica [AGENTS.md](../AGENTS.md).

1. Executa `git status -sb`, `git fetch origin main` i `git log -5 --oneline origin/main`. Conserva els canvis locals. Si treballes a main amb l’arbre net, actualitza amb `git merge --ff-only origin/main`. Comprova amb `git merge-base --is-ancestor c4fb827 HEAD` que tens la UI.
2. Llegeix [PROJECT.md](../PROJECT.md), [ROADMAP.md](../ROADMAP.md), [ADR 0053](adr/0053-remeses-sepa-pilot-bbva.md) i [README.md](../README.md). Per a Angular, consulta també [ZardUI](../frontend/src/app/shared/ZARDUI.md). Els noms d’endpoints i taules dels increments futurs són propostes. Ajusta’ls al codi que trobis.
3. Treballa amb dades fictícies, una base de proves dedicada i una clau de desenvolupament fora del repositori. No copiïs IBAN, documents, fitxers bancaris ni secrets del pilot als tests, registres o commits.

## Punt de partida verificat a main

| Commit | Funcionalitat disponible | On començar |
| --- | --- | --- |
| `0971ae8` | Generador CORE en EUR, XML pain.008.001.08. El BBVA va validar una mostra fictícia de dues ordres per 23,50 €. | [Contracte](../src/Application/Collections/ISepaFileGenerator.cs) i [generador](../src/Infrastructure/Collections/BbvaSepaCoreFileGenerator.cs) |
| `3077461` | Alta idempotent, consulta paginada per persona i revocació amb motiu. IBAN xifrat i resposta emmascarada. | [Servei](../src/Application/Collections/SepaMandateService.cs), [repositori](../src/Infrastructure/Collections/SepaMandateRepository.cs) i [protecció](../src/Infrastructure/Collections/SepaIbanProtection.cs) |
| `c4fb827` | Veïns → Mandats SEPA i Economia → Rebuts → Prepara un lot SEPA. | [UI de mandats](../frontend/src/app/sepa-mandates.ts), [UI de lots](../frontend/src/app/sepa-batch-preview.ts), [servei](../src/Application/Collections/SepaBatchPreviewService.cs) i [consulta](../src/Infrastructure/Collections/SepaBatchPreviewRepository.cs) |

La consulta actual és `GET /api/communities/{community}/sepa-batches/preview?creditorIdentifier=…&from=…&to=…&collectionDate=…`. L’administrador introdueix el creditor a mà. El servidor consulta fins a 5.000 rebuts amb saldo positiu, usa el període inclusiu de venciments i exigeix cobrament a partir d’avui i del final del període. La UI invalida el resultat quan canvien els filtres.

Cada fila identifica el rebut amb tipus, finca i ID. El pagador prové de la titularitat de la versió vigent. El total suma el pendent de les files amb un mandat vigent únic per persona i creditor. Els codis `missing` i `ambiguous` permeten explicar els bloquejos. La resposta actual omet la versió del rebut i l’ID del mandat. El recompte amb mandat vigent encara no acredita que el rebut es pugui enviar al banc. La consulta és de lectura i repetir-la no reserva rebuts.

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
- Es rebutgen les oficines 0000 i 9999 com al generador. Els noms admeten fins a 70 caràcters i es normalitzen en generar. Es desen en forma Unicode NFC i el text desat també ha de cabre en 70 caràcters, no només el text sense accents del fitxer (`28e7fdd`). El presentador és opcional, però cal indicar nom i identificador alhora.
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

**Fet quan** dues peticions simultànies des de connexions diferents pel mateix rebut produeixin una única reserva. Verifica reintent idempotent, cancel·lació, revocació entre consulta i desament i error a mitja operació sense capçalera ni línies orfes. Desar un lot no modifica el saldo cobrat.

## 4. Validar, generar i descarregar el fitxer immutable

- Confirma amb el responsable la seqüència de cada mandat, les dades del presentador, el concepte i el tractament dels mandats recuperats de la gestoria. El registre actual no informa de FRST, RCUR, FNAL o OOFF. No dedueixis la seqüència de la primera aparició a ComunitAPP. Verifica la correspondència entre creditor, referència, data de signatura i evidència.
- Revalida dins de l’operació de generació el saldo, la versió, les reserves, el perfil i la vigència del mandat. Si hi ha canvis, torna a la revisió. Comprova l’hora local de la comunitat en construir CreatedAt, especialment a mitjanit. Desa els instants d’auditoria en UTC.
- SepaIbanProtection ofereix Protect i Matches. Afegeix la lectura autenticada dins d’Infrastructure conservant compatibilitat amb els sobres existents. Verifica comunitat i mandat, i falla de manera segura amb clau errònia o dades manipulades. Evita que els IBAN en clar arribin a DTO, errors, traces o registres de diagnòstic.
- Construeix SepaDebitFile i invoca ISepaFileGenerator. Conserva MessageId estable de fins a 30 caràcters, EndToEndId únic per ordre, referència, signatura, seqüència, import i concepte. Reutilitza els límits i l’agrupació del generador. Prova accents, longituds, imports fora de rang i comptes rebutjats pel BBVA.
- Proposa `POST /sepa-batches/{id}/generation` i descàrrega autoritzada amb `no-store`. Conserva la instantània i els bytes exactes protegits, SHA-256, versió de format, actor i instant. Assegura una única generació efectiva davant reintents i concurrència. En cada descàrrega verifica la integritat i registra l’accés. Una nova descàrrega retorna els mateixos bytes. Defineix amb el responsable com actuar si es revoca el mandat després de generar o si un fitxer ja ha sortit del sistema.

**Fet quan** dues descàrregues tinguin el mateix hash i la mateixa data de creació, les sumes i els recomptes coincideixin amb el detall i una fallada no deixi un lot generat sense artefacte recuperable. Valida mostres fictícies amb els esquemes ISO i EPC i conserva les proves de regressió del generador.

## 5. Registrar la presentació i conciliar

- Segons l’ADR 0053, la pujada és manual a BBVA Empreses. El pilot requereix dues signatures. Després de descarregar, mostra pendent de presentació. L’administrador registra la presentació quan el banc la confirma amb les dues signatures. Conserva referència bancària, data, actor i evidència segons el circuit acordat.
- Defineix les transicions i les operacions permeses en un ADR abans d’habilitar-les. Separa estat del lot, resultat de cada ordre i conciliació. Confirma el tractament de rebuigs parcials, devolucions, cancel·lacions i representacions. Evita alliberar automàticament un rebut amb una ordre que encara es pot executar.
- Reutilitza CollectionService, els extractes manuals i el flux de devolucions. Prova abonament agrupat, coincidència parcial, devolució posterior, doble confirmació i correcció auditada. La confirmació de presentació no marca els rebuts com a cobrats.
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
