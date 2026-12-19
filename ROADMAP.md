# ComunitAPP — Full de ruta proposat

Prioritat actual: [portal en proves a mitjan gener de 2027 i producció preparada a finals de gener, amb cost contingut](docs/PILOT-GENER.md).
Estabilitzar el circuit econòmic existent, incloure traspassos entre comptes
propis per al compte de reserva i preparar l'operació. Les ampliacions
ajornables es reprenen a partir del febrer.
La primera remesa real continua prevista com a molt aviat per al febrer de 2027.

Vegeu l’[auditoria global i els increments prioritzats](docs/AUDITORIA-ARQUITECTURA.md) per reprendre el treball després del 5.4.

La fase 0 està implementada, verificada localment i aprovada el 3 de desembre de 2026.

## Etapes estratègiques i criteris de pas

Orientació del 12 de desembre de 2026. Es mantenen les fases tècniques i el registre d’increments de sota. Les etapes E1–E7 agrupen resultats de producte i no autoritzen implementacions. Vegeu [visió](PROJECT.md) i [ADR 0034](docs/adr/0034-evolucio-saas-ia.md).

| Etapa | Correspondència | Evidència per avançar |
|---|---|---|
| E1 · Nucli pilot | Fases 0–4 | Completar el circuit de comptabilitat, documents privats i incidències amb permisos provats entre comunitats i persones. Assajar amb dades fictícies. |
| E2 · Producció i validació | Fase 5 | Verificar desplegament automatitzat, reversió, restauració externa, alertes, MFA i revisió RGPD. Autoritzar les dades reals i validar el circuit amb la comunitat abans de comprometre IA. |
| E3 · Consulta documental | Fase 6 | Prova local de només lectura amb documents ficticis. Comparar cerca textual i híbrida en català i castellà. Exigir cites verificables, abstenció sense evidència i cap filtració als tests. |
| E4 · Accions assistides | Fase 6 | Provar cerca de duplicats i alta confirmada d’incidències. Repetir peticions sense duplicar-les i rebutjar permisos revocats. |
| E5 · Correu | Fase 6 | Avaluar classificació, urgències, notificacions internes i esborranys sobre una mostra revisada. Derivar ambigüitats a una persona i mantenir l’enviament extern desactivat. |
| E6 · Gestories de Valls | Fase 6 | Abans d’obrir accessos, provar delegació i revocació entre dues gestories i diverses comunitats. Mesurar estalvi net, errors i voluntat de pagament. |
| E7 · SaaS | Després del pilot comercial | Validar marge per subscripció incloent suport i inferència. Ampliar territori i capacitat segons demanda i càrrega mesurades. |

## Fase 0 — Fonaments (primera tasca per a Codex)
- [x] Inspeccionar repositori i versions disponibles; confirmar compatibilitat Angular/ZardUI.
- [x] Crear solució .NET amb Domain, Application, Infrastructure, Api i tests; frontend Angular standalone amb Signals i ZardUI.
- [x] Docker Compose de desenvolupament amb PostgreSQL; configuració d'exemple sense secrets.
- [x] Health endpoint, OpenAPI en desenvolupament, logging i tractament d'errors.
- [x] Shell responsive amb menú i selector de comunitat provisional, sense dades reals.
- [x] README amb instruccions de setup, build i tests; CI inicial.
- [x] Validar build i arrencada local.

Verificació local amb .NET SDK 10.0.404, Node.js 24, Angular 21.2.27, Tailwind CSS 4.3.5 i PostgreSQL 17. Han passat 3 proves d'API i 2 de frontend. PostgreSQL ha arrencat amb Compose i l'API ha retornat HTTP 200 a `/health`, `/health/ready` i `/openapi/v1.json` en desenvolupament. El build d'Angular i l'extracció de 9 missatges i18n també han finalitzat correctament. El workflow de CI queda preparat per a la primera execució a GitHub.

### Manteniment de la base tècnica

- [x] Actualitzar ASP.NET Core Identity i el runtime requerit a 10.0.16 pels avisos GHSA-47j5-f64q-w7xc i GHSA-fq9x-gv3c-8fxr.
- [x] Reduir la càrrega inicial d’Angular de 619 a 468 kB, mantenint el pressupost de 500 kB i la navegació per URL.

## Preparació dels recordatoris durant les fases 1–3

En revisar cada funcionalitat afectada, comprovar que les seves dades permetin identificar la comunitat, el registre d’origen, quan cal actuar i què resol el pendent. Reutilitzar les dades del mòdul responsable. El motor de regles, les tasques i els avisos es reserven per a la fase 4.

## Fase 1 — Identitat i comunitats

Primer increment d'API: model de comptes, comunitats i pertinences, migració inicial, sessions amb cookies i antifalsificació, i llista de comunitats de l'usuari autenticat. El backend també inclou administradors globals amb visibilitat del catàleg, administradors locals i alta només per invitació. Angular incorpora inici i tancament de sessió i consulta les comunitats de l'API. Queden pendents el lliurament i la recuperació per correu, i la validació operativa del lliurament de credencials inicials. Hi ha formularis per crear i acceptar invitacions, una ordre local per assignar administració a comptes confirmats i una alta transaccional del primer administrador global en una base de dades sense usuaris.

- [x] MFA TOTP amb codis de recuperació, obligatori per a administradors globals (ADR 0031).
- [ ] Identity i recuperació per correu pendents de completar (proveïdor de correu).
- [x] Gestió local d’usuaris des de la UI amb persona obligatòria, invitacions, revocació i activació/desactivació auditades.
- [ ] CRUD comunitats, finques, persones, titularitats, coeficients i càrrecs.
  - [x] Arxiu i restauració auditats de finques i persones, sense esborrat físic (ADR 0023).
- [x] Configuració pilot fictícia amb 8 finques, 10 persones i 11 titularitats via scripts/seed-pilot.ps1, validada en una BD temporal.
- [x] Tests d'aïllament entre dues comunitats, incloses escriptures i accessos directes per ID.
- [ ] En gestionar càrrecs i accessos, preveure la vigència dels nomenaments, la zona horària de la comunitat i la comprovació dels permisos vigents dels destinataris.

## Fase 2 — Economia
- [x] Catàleg global de plantilles i importació revisada de categories des del catàleg, Excel o CSV durant l'alta i des d'Economia (ADR 0042).
- [x] Catàleg de categories per comunitat amb historial i control de versions.
- [x] Regles de repartiment per coeficient o parts iguals, participants explícits, historial i previsualització exacta (ADR 0025).
- [x] Pressupost, reserva opcional, quotes mensuals i derrames amb repartiments consolidats i emissió de rebuts.
- [x] Economia → Rebuts amb filtres, totals, detall de cobraments i exportació CSV ([ADR 0043](docs/adr/0043-registre-rebuts.md)).
- [x] Registre inicial immutable de despeses i comptes de referència en EUR, amb auditoria i altes idempotents.
- [x] Conciliació manual de cobraments i pagaments parcials i agrupats, devolucions individuals i anul·lacions d’assignacions.
- [x] Corregir el pagador, anul·lar i tornar a emetre rebuts ordinaris amb historial i bloqueig per cobraments o devolucions vigents ([ADR 0046](docs/adr/0046-rectificacio-rebuts-ordinaris.md)).
- [x] Abonaments totals i parcials sobre factures pagades, conciliació, historial, anul·lació, ajustos entre exercicis, informe i exportació ([ADR 0049](docs/adr/0049-abonaments-proveidors.md)).
- [x] Altres ingressos sense rebut, amb disponible compartit, revisió, historial, anul·lació, tresoreria i exportació anual ([ADR 0055](docs/adr/0055-altres-ingressos.md)).
- [ ] Definir les transferències entre comptes propis i els casos pendents de [P1.3](docs/ECONOMIA-NEXT.md).
- [x] Lector CSV independent amb port d'Application, mapping explícit, imports exactes, errors per fila i límits de recursos; sense altes econòmiques.
- [x] Importació CSV amb columnes explícites, revisió persistent i errors per fila (ADR 0016/0017).
- [x] Perfils CSV de columnes persistents per compte, amb cerca i aplicació explícita.
- [x] Adaptador XLSX amb selecció expressa de full, normalització comuna, imports exactes i límits de lectura.
- [x] Detecció assistida del format de CSV i Excel (capçaleres, data, decimals, càrrec/abonament, files de títol a ignorar) com a proposta editable, amb plantilla CSV de format fix com a reserva ([ADR 0044](docs/adr/0044-importacio-extracte-assistida.md)).
- [x] Eliminació d'extractes totalment pendents (sense despeses, pagaments, devolucions ni regles associades), amb confirmació i registre d'auditoria immutable ([ADR 0045](docs/adr/0045-eliminacio-extractes-pendents.md)).
- [x] Desar les files inicials a ignorar en perfils de versió 2 i admetre perfils de versió 1 ([ADR 0018](docs/adr/0018-perfils-importacio-csv.md)).
- [x] Admetre extractes amb codificació Windows-1252 i imports amb separadors de milers estrictes ([ADR 0044](docs/adr/0044-importacio-extracte-assistida.md)).
- [x] Propostes de despesa i coincidències amb despeses existents; distingir ja importat, vinculat i possible duplicat, sense descartar càrrecs idèntics legítims.
- [x] Selecció i confirmació explícita de crear/vincular/ignorar/deixar pendent; cap alta automàtica. Idempotència, extractes solapats, auditoria i aïllament per compte/comunitat.

- [x] Consulta de despeses per període/concepte, total exacte i exportació CSV acotada.
- [x] Tauler econòmic global per comunitat ([ADR 0039](docs/adr/0039-tauler-economic.md)).
- [x] Impagats amb data de consulta, recompte i saldo de tota la cerca, exportació CSV completa fins a 5.000 rebuts ([ADR 0035](docs/adr/0035-devolucions-bancaries.md)).
- [ ] Validar amb el pilot si falten exportacions.
- [ ] Tests de precisió, totals, exempcions i històric.
- [x] A Tresoreria, distingir per compte la data fins a la qual hi ha cobertura bancària confirmada de l’instant de l’última importació. Provar que reimportar un extracte antic o duplicat no fa aparèixer el saldo com a actualitzat.
- [ ] Per als futurs indicadors, conservar la data de referència del saldo, la desviació per partida, els venciments i el pendent real dels rebuts després de cobraments parcials, devolucions i anul·lacions.
- [ ] Al final de la fase 2, assistent obligatori a pantalla completa per a comunitats noves. Desar i reprendre el progrés, reutilitzar els mòduls, validar pendents i activar explícitament ([ADR 0042](docs/adr/0042-onboarding-i-categories.md)).
  - [x] Backend de l'estat d'alta: progrés versionat, estat calculat per pas, mínims d'activació i activació idempotent i definitiva ([ADR 0051](docs/adr/0051-estat-alta-comunitat.md)).
  - [x] Assistent ZardUI a pantalla completa, redirecció d'administradors de comunitats en configuració i avís per a la resta de membres.
  - [x] Validar l’assistent a 1440/390 px amb dades fictícies, reprendre el progrés després de recarregar i activar amb els mínims complets.
  - [ ] Validar amb el pilot els mínims d'activació proposats.


### Revisió comptable de la fase 2 · [ADR 0047](docs/adr/0047-tracabilitat-economica.md)

- [x] Protegir els historials d’accés comunitari, titularitats corregides, coeficients, categories i perfils d’importació davant de modificacions i esborrats directes. Preservar les dades dels extractes durant la revisió i exigir traça d’eliminació.
- [x] Revisió bancària prèvia des de Pressupost → Seguiment amb període fiscal, saldo exacte de final d’exercici, pendents, errors i files sense data separades. Consulta sense bloqueig ni aprovació.
- [x] Tancament amb conciliació completa, conservació dels imports i pendents de l’exercici, acord, auditoria i bloqueig retroactiu ([ADR 0048](docs/adr/0048-tancament-exercici.md)).
- [ ] Definir les condicions per a una reobertura excepcional i altres ajustos entre exercicis.
- [ ] Mostrar indicadors per exercici amb data de tall, cobertura, diferències bancàries, pendents, errors i possibles duplicats. Permetre consultar els moviments que expliquen cada resultat.
  - [x] Targeta a Economia → Resum per compte: data de tall, darrer moviment i última importació, pendents, errors, saldo bancari i possibles duplicats ([ADR 0052](docs/adr/0052-indicadors-exercici.md)).
  - [x] Detall paginat de les files de cada indicador, amb accés a la revisió del moviment.
  - [x] Selector d’exercici a la targeta (P1.1 de l’[auditoria](docs/AUDITORIA-ARQUITECTURA.md)). Reutilitza els pressupostos de la comunitat ja començats i conserva l’exercici que tria el servidor per defecte. La mateixa data d’inici es fa servir al resum, al detall i a la paginació. En canviar de comunitat es reinicien la selecció i el detall, i les respostes antigues es descarten.
    - La targeta indica l’estat de l’exercici: en curs, pendent de tancar o tancat.
    - Un exercici o unes files no disponibles es mostren amb un avís, no com una llista buida.
    - Proves PostgreSQL a `FinanceRepositoryTests`: exercici no natural tancat amb el tall al final, exercici obert per defecte, saldos absents, data que no és l’inici de cap exercici, exercici d’una altra comunitat i accés revocat (resum i files).
    - Proves Angular a `financial-indicators.spec.ts`: canvi ràpid, canvi de comunitat i exercici o files no disponibles. Una prova de mutació sense la guarda de respostes antigues fa fallar dues proves.
  - [ ] Validar amb el pilot el criteri de files ignorades.
- [ ] Exportar l’exercici amb totals, detall, referències d’origen i historial de canvis. Verificar imports i aïllament per comunitat amb dades fictícies.
  - [x] Increment 1 (P1.2 de l’auditoria): inventari camp → origen → data de referència → permisos i llacunes a [EXPORTACIO-EXERCICI.md](docs/EXPORTACIO-EXERCICI.md).
    - Prova PostgreSQL `ClosedYearLedgersKeepTheirDetailAndResolveMovementsAfterLaterEvents`, que verifica:
      - el detall desat suma els totals desats;
      - el pendent del desembre es conserva després d’un pagament de gener;
      - els ID de moviment es resolen dins del període;
      - el nom de categoria es manté congelat;
      - l’exercici buit es desa com a `null` JSON;
      - l’ajust d’exercici anterior es conserva;
      - en un tancament antic, `PriorAdjustments` queda absent i no zero;
      - es denega l’accés sense administració.
  - [x] Increment 2: descàrrega ZIP amb sis CSV (resum, comptes, despeses, rebuts, moviments i traça), descrita a [EXPORTACIO-EXERCICI.md](docs/EXPORTACIO-EXERCICI.md#5-increment-2--descàrrega-de-lexercici).
    - Només per a administradors (`404` en qualsevol altre cas), amb `no-store` i `nosniff`.
    - Noms en tancar. Un exercici obert s’exporta com a provisional.
    - «No disponible» en lloc de zero. Els totals històrics es reprodueixen sempre; dues exportacions són idèntiques byte a byte només si cap font ha canviat. Els esdeveniments posteriors se separen a la traça.
    - Proves PostgreSQL i HTTP, tres mutacions del generador detectades i proves Angular.
  - [x] Correccions de l’[auditoria del ZIP](docs/AUDITORIA-EXPORTACIO-EXERCICI.md) (E1–E6):
    - E1: la modalitat estàndard té una llista explícita de camps sense text lliure ni noms de persones (sense conceptes, referències, emissors, descripcions de despeses, motius, acord ni qui va tancar).
    - E2: la traça porta l’ID de l’esdeveniment, de la línia afectada i de l’operació d’origen, també entre exercicis.
    - E3: registre i anul·lació en files separades, cadascuna amb el seu instant.
    - E4: estat «Vàlid» o «Amb error» i codis d’error a `moviments.csv`, amb la regla de còmput al resum.
    - E5: el navegador desa el nom que envia el servidor, amb un nom alternatiu segur.
    - E6: la data interna de les entrades ZIP es limita a 1980–2107; els CSV conserven les dates reals.
    - Proves `YearEndExportTests` (PostgreSQL real i generador) i `year-end-review.spec.ts`.
  - [ ] Validar el contingut de la modalitat estàndard amb el pilot i la gestoria abans de compartir el ZIP amb tercers.
  - [ ] Modalitat detallada amb el concepte bancari opcional, pendent de la validació RGPD i de la gestoria.

### Pla de tancament de la fase 2

1. Completat el circuit de rectificació de rebuts ordinaris i la integració dels ADR 0044 i 0045.
2. Validar amb el pilot el tancament, l’informe anual i els pendents que passen a l’exercici següent. Definir la reobertura excepcional.
3. Revisar altres ingressos sense rebut, comissions incloses i devolucions agrupades o parcials.
4. Completar l’assistent d’alta (ADR 0042) després de confirmar els mínims d’activació.
5. Fer una prova d’exercici complet amb dades fictícies. Quadrar imports per finca, període i comunitat, tornar a generar informes, verificar permisos, historial i absència de duplicats. Revisar els pendents amb el responsable del pilot abans de passar a remeses.

### Assaig del circuit econòmic amb una comunitat fictícia

- [x] Activar una comunitat amb sis habitatges i dos locals. Preparar un pressupost de 1.920,00 € amb dues regles de repartiment. Verificar quotes mensuals de 22,50 € per habitatge i 12,50 € per local amb l’exempció d’aigua aplicada.
- [x] Consolidar dotze períodes i emetre 96 rebuts. Importar 14 moviments d’un CSV fictici, comprovar que reimportar-lo recupera el mateix lot i conciliar els ingressos agrupats, la factura d’aigua i un retorn individual.
- [x] Verificar 60,00 € de despesa, 0,00 € pendent de pagar, 22,50 € pendent de cobrar i 1.837,50 € de saldo bancari confirmat. Contrastar el resum de despesa i el CSV amb els imports del tancament.
- [x] Repetir la sol·licitud de tancament amb la mateixa clau, conservar els totals i rebutjar una despesa retroactiva. Verificar que el lot no sigui accessible sota la URL d’una altra comunitat. Consultar el tancament i el pendent a la pantalla de revisió a 1440/390 px.

Queden pendents la validació dels mínims d’activació amb el responsable del pilot, la validació de l’exportació de l’exercici i els casos excepcionals de conciliació de la llista anterior. L’assaig utilitza extractes manuals i no inclou cap cobrament real.

### Ingressos d’extracte · casos de validació

- Distingir el cobrament de rebuts, l’ingrés sense rebut i l’abonament d’un proveïdor. Una transferència interna entre comptes requereix un tractament separat.
- Provar un ingrés de 150 € amb 100 € aplicats a un rebut i 50 € pendents. Si es confirmen els 50 € com a altre ingrés, Tresoreria ha de reflectir 150 € conciliats i el registre de rebuts només 100 € cobrats.
- Provar, dins d’un mateix exercici obert, una factura pagada de 300 € amb un abonament posterior de 40 €. Conservar la factura i el pagament originals. Mostrar l’abonament a la categoria de la despesa en la data de l’abonament i una despesa neta de 260 € si el període inclou tots dos moviments.
- Verificar conciliacions parcials, límits acumulats, reintents, anul·lacions amb motiu, aïllament per comunitat i informes entre dates. Comprovar que una assignació i la seva anul·lació no alterin el saldo bancari confirmat.

## Fase 3 — Remeses

El pilot de Teatre 8 farà servir BBVA Empreses per presentar les remeses manualment.
Consulteu la [guia d’implementació dels lots SEPA](docs/SEPA-NEXT.md) per reprendre el desenvolupament.
Vegeu l’[ADR 0053](docs/adr/0053-remeses-sepa-pilot-bbva.md).

- [x] Identificar el format de treball del pilot. La guia del BBVA documenta el Quadern 19-14, SEPA CORE en EUR, en XML `pain.008.001.08`. El portal mostra remeses CORE emeses i l’opció «Cobros → Subir fichero adeudos».
- [x] API de mandats per a administració de la comunitat. Alta i revocació idempotents, titular de la mateixa comunitat, evidència referenciada, historial i IBAN xifrat amb clau externa. Les respostes només inclouen els quatre darrers dígits.
- [x] Gestionar mandats des de Persones amb consulta, alta, revocació i IBAN emmascarat.
- [x] Titular del compte del mandat independent del propietari i del pagador. Obligatori a l’alta (proposat a partir de la persona), canvis verificats amb evidència i motiu, historial de només addició i nom del deutor a l’XML. Un mandat sense titular bloqueja el cobrament (`holder`) i no es pot canviar mentre sigui en un fitxer generat o descarregat i no pujat.
  - [x] Correccions A3, A4 i M4 ([ADR 0053](docs/adr/0053-remeses-sepa-pilot-bbva.md#titular-del-compte-del-mandat)):
    - A3: la generació envia la versió del titular revisada per línia; si ha canviat, 409 i nova revisió.
    - A4: instàntania immutable del deutor de cada ordre (`sepa_file_debtors`). El detall històric coincideix amb l’XML encara que el titular canviï. Els fitxers anteriors es reconstrueixen amb la versió vigent en generar-los; sense versió, la descàrrega queda bloquejada.
    - M4: una referència de confirmació del banc no s’hereta si canvien l’antelació, l’hora límit, la zona, el calendari o les signatures. El marge intern no compta com a terme contractual.
- [ ] Configurar el creditor i el compte de cobrament per comunitat, recuperar les referències i dates dels mandats vigents de la gestoria i comprovar que corresponen al creditor del pilot. Incorporar el document acreditatiu privat.
  - [x] Perfil creditor versionat a Configuració → Remeses SEPA amb compte de tresoreria, IBAN xifrat i emmascarat, i emplenament del creditor a Rebuts (increment 2 de la guia). Un sol perfil per ara, amb un model que en permeti més per a administradors de finques. El presentador és la mateixa comunitat.
  - [x] Compte preferit amb estrella, únic per comunitat, proposat per defecte com a compte de cobrament. Els contactes preferits fan servir la mateixa estrella.
- [x] Previsualitzar el lot des de Rebuts emesos per període, creditor i data prevista de cobrament. Mostrar imports pendents, nombre d’ordres, total i bloquejos per mandat.
  - [x] Proves de pagador, saldo, devolucions, bloquejos, límits de període i dia, límit de 5.000 rebuts i respostes obsoletes a Angular (increment 1 de la guia).
  - [x] Un rebut amb una devolució vigent queda «Retornat, pendent de revisar» i fora del total fins que l’administració hi registra una nota de només addició. Una devolució nova el torna a bloquejar.
- [x] Desar el lot i impedir que un rebut es presenti dues vegades. Reserva en desar l’esborrany i alliberament segons l’ADR 0053. Un rebut retornat queda pendent de revisar fins que l’administració el marqui com a cobrable amb una nota. Tots els rebuts a punt surten marcats i se’n pot desmarcar qualsevol; els pagats en part es cobren per l’import pendent.
  - [x] Etiqueta «Parcialment cobrat» amb l’import original a la previsualització.
  - [x] Regles de candidats compartides per previsualitzar i desar; la revisió inclou la versió del rebut, el mandat i el perfil.
  - [x] Esquema dels lots: capçalera immutable, línies amb una sola reserva activa per rebut i historial d’esdeveniments.
  - [x] Desar, llistar, consultar i cancel·lar esborranys per API, amb idempotència i contrast amb la revisió. La previsualització marca els rebuts reservats.
  - [x] Selecció, confirmació i desament de l’esborrany a Rebuts, amb reintents segurs. Llista i detall dels lots a Rebuts → Lots SEPA, amb avís de rebuts canviats i cancel·lació amb motiu.
- [x] Implementar el generador natiu CORE via `ISepaFileGenerator` per al cas inicial amb comptes espanyols i mandats sense modificacions. Validar l’XML fictici amb els esquemes ISO i EPC i provar totals, agrupació i dades invàlides.
- [x] Comprovar l’XML fictici v3 amb «Test de ficheros» del BBVA. Format correcte, un fitxer correcte i cap d’incorrecte, dues ordres i 23,50 €.
- [x] Integrar el generador amb els lots i conservar la versió exacta del fitxer, la instantània i la traça de descàrrega.
  - [x] Lectura autenticada dels IBAN xifrats de mandats i compte creditor, només per generar el fitxer.
  - [x] Generació RCUR amb revisió de conceptes i confirmació documental per lot. XML xifrat immutable, SHA-256, revalidació i registre de cada descàrrega. Cancel·lació amb motiu i confirmació que no s’ha pujat al banc.
- [x] Confirmar que el BBVA requereix doble signatura per al compte del pilot.
- [ ] Primera remesa real del pilot prevista com a molt aviat el febrer de 2027. Abans del primer cobrament, verificar l’identificador complet del creditor, el permís de pujada, les autoritzacions del compte i l’acceptació del fitxer al banc corresponent. Revisar el titular de tots els mandats existents amb el document signat. Obtenir autorització abans de presentar una remesa real.
- [x] Registrar manualment la pujada, les autoritzacions pendents i la presentació confirmada, inclosa la confirmació immediata. Historial bancari amb referències i data sobre el perfil original. Es conserven les reserves.
- [x] Registrar resultats i rectificacions per ordre. Vincular imputacions exactes d’abonaments individuals o agrupats, revisar devolucions conciliades i alliberar selectivament reserves amb confirmació i justificant.
- [x] Resum de totes les ordres de la remesa amb recomptes, imports originals i filtres per resultat i incidències.
- [x] Tancament manual auditat de remeses amb totes les ordres resoltes i nova revisió després d’una devolució, anul·lació o rectificació. Independent de la presentació, sense alterar saldos ni reserves.
- [x] Resoldre els dos bloquejos de l’[auditoria SEPA](docs/SEPA-AUDIT.md) sobre el compte de la quota i les cancel·lacions obsoletes.
  - Verificació P0 del 17/12/2026 sobre `cda29ab`: A1, A2 i M1–M3 continuaven oberts al codi.
  - Corregits després:
    - A2: cancel·lacions obsoletes (`49f4c8a`).
    - A1: compte de la quota (`f07bf61`).
    - M2 i M3: import màxim i clau absent o mal formada (`6685012`).
    - M1: identificació de moviments i autoria a l’historial.
  - Cada correcció té proves de PostgreSQL i del frontend.
  - Regularització manual i auditada de les quotes A1 des de Rebuts emesos, amb motiu, confirmació, historial i bloqueig per lots actius, cobraments o exercici tancat.
  - Terminis versionats per compte bancari: antelació, marge intern, hora límit, zona horària, calendari i signatures. La previsualització en mostra la simulació sense bloquejar el lot.
  - Pendent:
    - Repetir les proves amb el banc abans del pilot.
    - Confirmar per escrit el termini i l’hora límit del BBVA i decidir si un lot fora de termini s’ha de bloquejar.
- [ ] Auditar el circuit complet abans de producció. La sincronització bancària queda pendent.

## Fase 4 — Operativa
- [ ] Vincular justificants i actes als registres i informes aprovats. Afegir els justificants absents als indicadors i als recordatoris configurables.
- [ ] Validar els permisos per a una revisió externa temporal de només lectura per comunitat i exercici, amb caducitat, revocació i traça de consultes i descàrregues.
- [ ] Documents privats, proveïdors, pressupostos, contractes i assegurances.
- [ ] Incidències de tipus tiquet amb estat, historial, fotos i seguiment des del portal.
- [x] Agenda de contactes de professionals i contacte preferit per comunitat (ADR 0032).
- [ ] Agenda, tasques i recordatoris configurables per comunitat.
  - [ ] Configurar a cada comunitat l’activació, els llindars dels indicadors, la periodicitat i l’antelació dels avisos. Aplicar la mateixa regla a l’indicador i a la tasca corresponent.
  - [ ] Mostrar al tauler els pendents amb prioritat, venciment, responsable i accés al registre d’origen. Preveure tasques manuals i recurrents, ajornaments, comentaris i historial.
  - [ ] Generar tasques per extractes desactualitzats, saldo mínim, desviacions pressupostàries, impagats, remeses, renovacions i assemblees. Resoldre-les quan desaparegui la causa.
  - [ ] Provar que cada comunitat, regla, origen i període tingui com a màxim una tasca oberta. Un extracte que cobreix la data requerida resol només el pendent del compte corresponent.
  - [ ] Oferir avisos interns amb preferències per usuari. Comprovar permisos i revocacions abans de mostrar o enviar avisos. Incorporar el correu i les notificacions mòbils quan els canals estiguin disponibles.
- [ ] Juntes, convocatòries, assistència, representació, acords i actes PDF; revisió jurídica prèvia a automatitzacions.
- [ ] Signatura digital de les actes; eina, proveïdor i validesa jurídica per decidir.
- [ ] Comunicacions i correu transaccional.

## Fase 5 — Pilot de producció
- [x] Laboratori local amb portal/API, TLS, PostgreSQL privat, migrador separat, rol SQL restringit i còpia age restaurada en un projecte aïllat ([guia i verificacions](docs/DESPLEGAMENT-LOCAL.md), [ADR 0056](docs/adr/0056-preparacio-desplegament-i-rag.md)). La validació local no substitueix els requisits de producció de sota.
- [ ] Confirmar proveïdor, domini i cost del pilot segons la [proposta ADR 0050](docs/adr/0050-desplegament-pilot.md) i validar primer el desplegament amb dades fictícies.
- [ ] Verificar que el rol PostgreSQL de l’aplicació no pugui truncar taules, desactivar proteccions ni executar migracions. Restaurar una còpia i comprovar els historials.
- [ ] Revisió de seguretat i RGPD, MFA, backups i restauració, monitoratge.
- [ ] Desplegament controlat i importació autoritzada de dades reals.
- [ ] Validar processos amb la comunitat abans de substituir l'administració externa.

## Fase 6 — Evolució
- [ ] Portal propietari amb vincle compte/persona/comunitat, dades i rebuts propis, incidències pròpies, calendari, actes i confirmació d'assistència.
- [ ] PWA, notificacions i eventual Capacitor.
- [ ] Automatitzacions i integracions segons necessitats reals.

## Prompt inicial per a Codex
Llegeix AGENTS.md, PROJECT.md i ROADMAP.md. Inspecciona el repositori. Proposa un pla per a la fase 0 i implementa únicament els fonaments tècnics, sense dades reals ni lògica financera. Si el repositori ja conté codi, preserva'l i adapta el pla. Comprova compatibilitats, executa els builds i tests disponibles, documenta com arrencar l'entorn i indica qualsevol bloqueig. No comencis la fase 1 fins que validem la fase 0.

Verificació del 3 de desembre de 2026 amb Chromium i PostgreSQL aïllat: inici de sessió amb administrador fictici, restauració després de recarregar i tancament de sessió correctes. Corregit el proxy local perquè connecti amb l'API per HTTPS. Recorregut d'invitacions validat el 4 de desembre de 2026 amb dos contextos Chromium: creació, acceptació mòbil, accés com a membre, absència de controls d'administrador i rebuig de reutilització del codi. Vista de 390 × 844 sense desbordament horitzontal.

Gestió de comunitats: consulta per ID, creació per administrador global i edició per administrador local implementades. Angular incorpora formularis i refresc del selector. Proves de formularis i aïllament d'API disponibles. Formularis validats en Chromium amb PostgreSQL el 4 de desembre de 2026: creació, selecció, edició, recàrrega i rebuig de zona horària invàlida.

Increment de finques: habitatges i locals amb clau composta per comunitat,
migració EF, llista/consulta/alta/edició a l'API i formularis Angular.
Els repartiments podran ser per coeficient o a parts iguals segons configuració.
Formularis de finques validats en navegador durant la revisió completa de UI del 5 de desembre.

Refactorització arquitectònica del 5 de desembre de 2026: casos d'ús extrets
a Application amb interfícies de persistència i Identity implementades a
Infrastructure. Endpoints HTTP simplificats. Projecte de proves unitàries
Application.Tests i proves d'arquitectura afegits. Vegeu ADR 0004.

Classes base incorporades i aplicades segons ADR 0005: BaseController, BaseLogic i BaseRepository<TEntity>. Migració a controladors ASP.NET Core amb rutes explícites i verificació HTTP/CSRF amb PostgreSQL.

ADR 0006 documenta l'evolució arquitectònica acordada per a escalabilitat, testabilitat, Clean Architecture i SOLID. Implementació pendent, amb prioritat de domini, validació i concurrència abans d'ampliar titularitats i economia.

Tancament de mancances de l'ADR 0006 a l'abast actual: invariants encapsulades,
PropertyKind, FluentValidation i codis d'error, versions amb conflictes HTTP 409,
altes amb permisos atòmics, paginació, índexs, claus compartides de Data Protection
i proves d'arquitectura ampliades. La matriu docs/architecture/adr-0006-conformitat.md
recull els criteris i les condicions de futures funcionalitats. La validació de
producció continua dins de la fase de desplegament.

Última revisió arquitectònica completada el 5 de desembre de 2026 amb
32 proves unitàries, 22 d'API/arquitectura/PostgreSQL i 8 d'Angular correctes.
Configuració de Data Protection reforçada i regles actualitzades a l'ADR 0006.

Persones: primer increment amb nom i correu opcional, sense compte obligatori.
Gestió restringida a administradors locals. Fitxes separades per comunitat.
La vinculació amb comptes i les titularitats amb vigència segueixen pendents.

## Revisió completa de la UI · 5 de desembre de 2026

La integració inicial de ZardUI es limitava als botons i no cobria tota la UI.
S'ha refet l'accés, el shell i totes les vistes funcionals existents amb els
components oficials i el tema neutral complet. Vegeu ADR 0008 i la procedència
fixada a `frontend/src/app/shared/ZARDUI.md`.

- Navegació per seccions: inici, finques, persones, invitacions i comunitats.
- Targetes, camps, selectors natius, taules, botons, badges i avisos ZardUI.
- Formularis accessibles amb estats invàlids, accions deshabilitades i feedback.
- Cerques de finques/persones connectades amb l'API i paginació conservada.
- Canviar de comunitat retira les seccions no autoritzades, invalida les
  respostes de cerca anteriors i descarta els codis d'invitació de l'anterior.
- Build de producció sense advertiments, 14 proves Angular correctes i
  extracció de 142 missatges i18n.
- Chromium amb PostgreSQL: entrada/recàrrega/sortida, alta/edició/cerca de
  finques i persones, alta/edició de comunitats, creació/acceptació d'invitació
  i permisos de membre. Revisió visual de les seccions a 1440 px i ús mòbil
  a 390 px, sense desbordament horitzontal de pàgina ni errors JavaScript.

No s'afegeixen mòduls de negoci ni es desplega a producció. La previsualització
privada utilitza dades fictícies; els tiquets i l'agenda continuen pendents.

Separació de modes d'entitat: Comunitats mostra consulta, alta o edició de
manera excloent. Finques i Persones només obren l'alta amb una acció explícita;
desar o cancel·lar tanca l'editor i torna a la llista, sense obrir una alta buida.
Build i 17 proves Angular correctes, incloent regressió de modes i PUT d'edició.
Recorregut Chromium d'aquesta correcció: modes de comunitat excloents,
alta explícita i cancel·lació/edició de finques i persones; revisió visual
en escriptori i a 390 px, sense desbordament horitzontal.

## Titularitats amb històric · primer increment

- [x] Relació molts a molts entre persones i finques d'una mateixa comunitat.
- [x] Registre de període i finalització amb DateOnly, data final inclosa i versió.
- [x] Actor i instant UTC de cada operació, preservació del registre original.
- [x] Claus foranes compostes i exclusió temporal PostgreSQL sota concurrència.
- [x] Consulta/alta/finalització per administradors locals amb CSRF i control al servidor.
- [x] UI ZardUI amb modes excloents, selector de persones paginat i vista mòbil de targetes.
- [x] Flux de rectificació històrica amb traçabilitat addicional (ADR 0010).
- [ ] Percentatges de copropietat i efectes econòmics/jurídics, segons regles per concretar.

Validació: 39 proves unitàries, 26 d'API/arquitectura/PostgreSQL i 23 Angular
correctes. Model EF sense canvis pendents i build Angular dins del pressupost.
Chromium: dos copropietaris d'un habitatge, una mateixa persona en habitatge i
local, rebuig de solapament, finalització, registre de període posterior i
històric conservat. Dates comprovades amb navegador en zona America/Los_Angeles.
Vegeu ADR 0009. La fase activa continua essent la 1.
La revisió visual final confirma targetes mòbils amb dates i accions visibles,
i formulari de finalització separat. Extracció i18n completada amb 201 missatges.

## Alta directa de períodes històrics tancats

L'alta de titularitat admet data final opcional. Es pot registrar un període
antic després d'haver registrat el vigent, sense modificar aquest últim.
La validació de dates es fa al client, a Application i al domini; l'exclusió
PostgreSQL manté la protecció contra períodes superposats, amb límits inclusius.
L'actor i els instants de registre es desen atòmicament, també per a períodes tancats.

Build de producció correcte. 40 proves unitàries, 26 API/arquitectura/PostgreSQL
i 25 Angular correctes (91 en total). Verificat amb navegador: alta d'històric
posterior al registre vigent, auditoria vigent intacta, dates invàlides bloquejades,
rebuig de solapament inclusiu i UI ZardUI en escriptori i mòbil.
No requereix migració nova; la fase activa continua essent la 1.

## Rectificació de titularitats · 6 de desembre de 2026

Rectificacions implementades amb registre substitutiu, motiu obligatori i
auditoria d'actor/instant/instantànies. Es conserva l'original, que queda marcat
com a rectificat. Les escriptures són transaccionals, autoritzades i condicionades
a versió; un conflicte desfà també el marcat de l'original. L'exclusió temporal
considera només registres no rectificats. Vegeu ADR 0010.

UI ZardUI amb mode de rectificació propi, dades preemplenades, cancel·lació i
vista d'auditoria paginada; validada en Chromium en escriptori i a 390 px,
sense desbordament horitzontal. Recorregut: rectificació de període tancat,
preservació de l'original i rollback davant d'un solapament.

Proves locals: 45 unitàries, 30 API/arquitectura/PostgreSQL i 28 Angular.
Build de producció dins del pressupost i model EF sense canvis pendents.
La fase activa continua essent la 1.
Extracció i18n completada amb 230 missatges. La migració preserva titularitats
anteriors; el rollback destructiu després d'una rectificació es rebutja.

## Consulta de titularitats des de Persones

Persones → Finques mostra la consulta inversa de titularitats, amb habitatges,
locals i períodes, cerca, paginació i indicació de registres rectificats.
El servei consumeix un port de lectura específic i comprova la persona i les
files al servidor, segons els permisos d'administració local ja acordats.
La UI és de consulta, separada de les altes/edicions, i usa ZardUI amb targetes
mòbils i taula d'escriptori. No canvia l'esquema ni els permisos.

Verificació: 47 unitàries, 30 API/arquitectura/PostgreSQL i 31 Angular (108),
build de producció dins del pressupost i recorregut Chromium d'escriptori/mòbil.
Cobertura de diverses finques per persona, tipus, filtres, pàgines disjuntes,
versions rectificades, denegació a membres/globals sense administració local
i respostes antigues després de canviar de comunitat.

## Configuració del model de coeficients

Implementat el model per comunitat: percentatges per defecte o pesos relatius,
amb historial de revisions immediates, motiu, actor i instant, administració
local, versió optimista i protecció CSRF. UI ZardUI amb consulta, configuració
i historial separats. ADR 0011 defineix el contracte i les garanties.

Pendents: valors decimals per finca amb històric, validació de totals, regles de
despesa amb participants/exempcions i vigència, arrodoniment i repartiments.
El model de coeficients i les regles de despesa són conceptes independents.
La fase activa continua essent la 1.

Verificació del model: 115 proves correctes, build de producció dins del
pressupost, model EF sense canvis pendents i extracció i18n (305 missatges).
Chromium confirma configuració inicial, canvi, historial i conflicte entre
pestanyes; vista d'escriptori i mòbil sense desbordament horitzontal.

## Valors de coeficient i patró de gestió · 6 de desembre de 2026

Implementat Finques → Coeficient: consulta, configuració i historial separats.
Numeric(28,6), API de text decimal exacte, zero explícit, valors pendents i
model versionat. Canvis immediats amb motiu/actor/instant, FK compostes, CSRF,
versions i lock de comunitat compartit amb canvis de model. ADR 0012.
No es converteixen ni es reutilitzen valors antics després d'un canvi de model.

Aplicat Table i Pagination oficials ZardUI a les quatre taules actuals, amb
densitat persistent, mida de pàgina, ordenació remota estable i lookahead.
API window optativa compatible amb clients anteriors. Targetes en mòbil,
jerarquia i espaiat comuns, accions agrupades i vistes sota demanda.

Validació local: 65 unitàries, 33 API/arquitectura/PostgreSQL i 43 Angular
(141). Build inicial aproximadament 471 kB, sota el pressupost de 500 kB.
Migració aplicada a previsualització i model EF sense canvis pendents.

Pendents abans dels càlculs: validació agregada de coeficients/participants,
regles de despesa i vigència, arrodoniment monetari i tractament de residus.
La fase activa continua essent la 1.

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

Validació: 60 proves Angular (18 fitxers), build de producció correcte i
extracció i18n (482 missatges). Bundle inicial de 506,58 kB amb advertiment
sobre el llindar orientatiu de 500 kB; no s'han ampliat els pressupostos.
Chromium comprova enrere/endavant natius, recàrrega i entrada directa,
retorns sense bucles, canvi/restauració de comunitat, titularitats, formularis,
persones, despeses, alta global i gestió central de coeficients. Validació
visual en mòbil/escriptori i assert de cap POST/PUT/PATCH/DELETE durant aquests
recorreguts (excepte el login). No s'han alterat dades de negoci.

## Requisit d'importació bancària assistida · 8 de desembre de 2026

Incorporat el requisit de l'usuari al producte, la fase 2 i l'ADR 0016.
CSV és la primera iteració proposada; XLSX tindrà el mateix contracte normalitzat.
La importació només proposa i detecta coincidències: no crea despeses ni marca
pagaments sense acció explícita. Es distingeixen reimportacions, vincles
confirmats i candidats manuals per evitar dobles altes sense perdre càrrecs
legítims iguals. L'abast actual de codi continua sent categories (ADR 0014);
Expense/comptes/moviments i aquest flux encara no estan implementats.
No es canvia la fase activa ni es creen moviments o despeses de prova.

## Implementació inicial del lector CSV · 8 de desembre de 2026

Implementats port/DTOs de lectura i adaptador CSV a Infrastructure, amb DI i
proves de formats, límits i decimals exactes. No s'afegeixen dependències,
migracions, endpoints ni UI de càrrega. La lectura no té cap repositori ni
capacitat d'escriure despeses o moviments. En aquell increment la moneda estava pendent; queda resolta per la confirmació
EUR/2 decimals registrada a l'apartat següent.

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

Aquest increment inicia les operacions econòmiques bàsiques de la fase 2.
No dona per acabats els pendents d'identitat/correu/MFA ni habilita producció,
rebuts, repartiments, remeses o conciliació.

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

Configuració reutilitzable immutable amb nom únic per comunitat/compte, creador
i instant. Layout de Domain compartit amb el parser, port i servei Application,
repositori autoritzat i migració additiva. Consulta/cerca paginada i alta
idempotent. No es guarden fitxers ni dades de files en els perfils.

La importació ofereix aplicar el format i desar les columnes actuals amb un nom
nou. Aplicar mai importa un fitxer i obliga a confirmar EUR novament. Canvis
manuals durant una càrrega i respostes d'un context anterior no se sobreescriuen.
Registre/decisions financeres i empremta de reimportació preservats. ADR 0018.
XLSX, edició/arxiu de perfils, rectificacions i conciliació continuen pendents.

Validació de l'increment: 94 proves Application, 57 API/arquitectura amb
PostgreSQL real i 68 Angular (219). Build correcte, model EF sincronitzat i
655 missatges i18n. Bundle inicial 511,19 kB amb advertiment sobre 500 kB;
no s'han modificat pressupostos. Recorregut Chromium de desat sense fitxer,
recuperació després de recarregar, aplicació completa, nova confirmació EUR,
paginació, duplicat de nom, canvi de compte i càrrega amb perfil. Vistes
390/1440 px sense desbordament i sense errors JavaScript. Les proves de navegador
no creen despeses; el lot de prova queda Pending a la comunitat fictícia.

## Importació Excel · 8 de desembre de 2026

ADR 0019 implementat: port de workbook i lector OOXML acotat amb ZipArchive i
XmlReader de .NET, sense dependències noves. Normalitzador compartit amb CSV.
Tria expressa de full, dates 1900/1904 i imports exactes; fórmules/cel·les amb
errors queden invàlides, sense usar valors calculats en memòria cau. Límits de
ZIP/XML/files/cel·les i cap resolució externa. XLS/XLSM no admesos.

Inspeccionar no escriu dades. Preparar crea propostes; reimportar el mateix
compte/fitxer/full/mapping recupera el lot. Confirmació de despesa separada,
mateixos permisos i transaccions. Perfils existents reutilitzables per columnes;
full i confirmació EUR es trien per cada fitxer. Sense migració de BD.

Validació: 95 proves Application, 89 API/arquitectura/PostgreSQL i 70 Angular
(254). Suite completa prèvia de backend i comprovació addicional del nou cas de
fulls de gràfics; normalitzador CSV sense regressions. Build correcte i model EF
sense canvis pendents. 665 missatges i18n. Bundle inicial 511,19 kB amb avís
sobre 500 kB, sense canviar pressupostos. Chromium amb llibre openpyxl fictici,
tria de full, errors per fila, confirmació expressa, reimportació, diferents
fulls, recàrrega i mòbil; cap despesa automàtica ni errors JavaScript.

## Consulta i exportació de despeses · 8 de desembre de 2026

ADR 0020 implementat: consulta de només lectura amb dates inclusives/cerca,
total i recompte del conjunt complet, taula paginada/ordenada i CSV amb els
mateixos filtres. Total SUM numeric materialitzat com a text, sense overflow
.NET ni conversió a Number en Angular. Lectura coherent RepeatableRead.

Ports específics, BaseLogic/BaseRepository/BaseController, administració local
i filtres de tenant al servidor. Exportació màxima 5.000 registres, sense
truncament silenciós; camps escapats i protecció de fórmules de full de càlcul.
Pestanya Resum amb ZardUI, retorn de detall conservant filtres en memòria i
neteja en canviar de comunitat. Sense migració, dependències ni canvis econòmics.

Validació: 96 proves Application, 94 API/arquitectura/PostgreSQL i 74 Angular
(264). Model EF sense canvis pendents. Build correcte amb advertiment de bundle
inicial 512,00 kB davant 500 kB, sense modificar pressupostos; 694 missatges i18n.
Chromium a 390/1440 px: dates límit, totals globals, paginació/ordre, menú de taula,
retorn natiu conservant filtres, dates invàlides i recàrrega. CSV descarregat i
llegit amb un parser independent: 13 files, suma exacta 78.22, dates inclusives,
cometes/salts preservats i fórmula neutralitzada. Cap error JavaScript.

## Usuaris amb persona obligatòria · 8 de desembre de 2026

Criteri explícit de l'usuari: persona sense usuari permesa, accés comunitari
sense persona prohibit. Secció Usuaris amb taules i modes separats de gestió,
invitacions sempre vinculades a una persona i baixa local conservant dades.
Correu de contacte independent del d'accés, sense vinculacions inferides.

FK composta, unicitat, IsEnabled/versions, verificació SQL d'accés actiu i
historial transaccional. Protecció del propi accés i d'administrador actiu.
Administració de plataforma independent. Dos passos de migració amb mapatge
explícit dels accessos antics i revocació de codis antics sense persona.
Lliurament automàtic, recuperació, MFA i portal propi
continuen pendents. No s'ha avançat en altres mòduls funcionals. ADR 0021.


## Administració comunitària reservada a globals · 8 de desembre de 2026

- [x] Nomenar/retirar administradors des de Comunitats, només per administradors globals.
- [x] Protegir administradors davant canvis de rol i desactivacions locals.
- [x] Persona prèvia, accés actiu per nomenar, versió/motiu/auditoria i protecció del darrer administrador.
- [x] Onboarding per UI d’una comunitat nova: global crea persona, convida i nomena el primer administrador després de l’acceptació (ADR 0024).

## Càrrecs de junta · implementat el 8 de desembre de 2026

- [x] Panell a Configuració de comunitat, separat dels rols tècnics d’accés.
- [x] President obligatori i càrrecs addicionals definibles per comunitat (secretari, vicepresident, etc.).
- [x] Nomenaments vinculats a persones, tinguin usuari o no.
- [x] Historial de titulars, nomenaments i renovacions, preservant els anteriors.
- [x] Criteri confirmat i implementat: esborrany/confirmació de junta, titular únic per càrrec i acumulació per persona.
- [ ] Quan existeixi el mòdul de documents/actes: vincular cada nomenament a l’acta emmagatzemada que l’aprova. No substituir l’acta per text lliure ni crear enllaços a documents inexistents.

Fotografies immutables de junta completa, dates civils, motiu/actor/UTC, versions,
bloqueig per comunitat i transacció. Confirmar exigeix president; un esborrany
posterior no altera la junta vigent. Sense altes de compte ni canvis de rols. ADR 0022.

## Revisió de continuïtat · 9 de desembre de 2026

Integrats sis commits de l’usuari (fae7b55…8df556c): arxiu/restauració de persones
i finques, globals amb administració de totes les comunitats (ADR 0024), Veïns
com a secció unificada i selector de titulars en viu sense accents.

- [x] Actualitzar proves de UI a Veïns i selecció explícita del selector nou.
- [x] Arxiu coherent amb noves titularitats, invitacions, reactivació d’accessos i juntes.
- [x] Serialitzar arxiu amb altes/rectificacions i aplicar data civil comunitària.
- [x] Cerca literal sense accents/majúscules al servidor, paginació acotada i cerca en viu.
- [x] Historial d’accés accessible des de Veïns, rutes i respostes tardanes protegides.
- [x] Auditoria d’arxiu immutable i rollback protegit amb migració additiva.

Les regles econòmiques i l’efecte d’una finca arxivada sobre futurs repartiments
s’han de definir en el seu increment. Aquesta revisió no reinterpreta coeficients,
imports ni les fotografies dels registres econòmics existents.


## Revisió de continuïtat · 10 de desembre de 2026

Revisats els quatre commits f5346df…acd4c02: regles de repartiment, UI,
configuració local i signatura digital d'actes com a tasca futura per decidir.
Restaurat l'ítem de juntes que havia quedat tallat al full de ruta.

- [x] Historial de regles immutable al domini i PostgreSQL, incloses altes tardanes de participants; migració additiva i rollback protegit.
- [x] Permís i versió a les escriptures SQL, lectura coherent RepeatableRead i desempat d'arxius amb el mateix instant per versió.
- [x] Edició de regles amb finques arxivades conservant els participants explícits; les finques arxivades continuen excloses del càlcul.
- [x] Taula ZardUI amb icones, menú al darrer th, densitat, cerca/ordre/paginació remots i refresh al peu; historial paginat i navegació enrere/recàrrega.
- [x] Respostes tardanes descartades en canviar de comunitat i missatges dels errors de càlcul traduïbles.
- [x] Corregit el catch del seed que contenia dues còpies del mateix script: restaurat exactament el fitxer validat al commit 16eb58c, sense tornar a executar-lo sobre el pilot.
- [x] Arrencada d'API alineada amb el proxy Angular i el README (HTTPS localhost:5001).

Validació: 122 proves Application, 111 API/arquitectura/PostgreSQL i 95 Angular
(328), totes superades. Build Release correcte, model EF sense canvis pendents
i extracció de 967 missatges i18n. Bundle inicial 512,05 kB amb l'avís existent
sobre 500 kB, sense canviar pressupostos.

Chromium a 1440/390 px: alta/edició, suma exacta, exclusió d'arxivades, historial,
retorn natiu i recàrrega, cerca, paginació, densitat i normalització dels coeficients
actuals. Sense desbordament global ni errors JavaScript. Proves en comunitats
fictícies dedicades, sense crear despeses. Previsualització migrada amb backup
previ i sense modificar el pilot. Quotes, rebuts i consolidacions continuen pendents.


## Càrrega inicial de la UI · 11 de desembre de 2026

- [x] Separar la configuració de comunitat del shell en una composició diferida, conservant els modes i la navegació existents.
- [x] Diferir l'editor i les invitacions, esperant el resultat de restaurar la sessió abans de mostrar la invitació anònima.
- [x] Permetre al compilador eliminar factories de variants estàtiques no utilitzades, amb adaptacions traçables del codi oficial.
- [x] Comprovar el graf estàtic i les peticions reals: configuració, editor i invitacions fora del paquet inicial; gestió carregada en obrir-la.

Bundle inicial de producció: de 512,05 a 496,01 kB (16,04 kB menys),
transferència estimada 127,15 kB. Sense advertiment de mida i sense modificar
els límits de 500 kB/1 MB. Cap dependència nova ni canvi de backend o de negoci.

Validació local: 95 proves Angular superades, build de producció correcte i
extracció de 972 missatges i18n. Chromium a 1440/390 px: inici de sessió,
invitacions anònimes/autenticades i acceptació real en una comunitat fictícia,
edició amb enllaç directe, recàrrega/desat/cancel·lació, retorn des de coeficients
i càrrecs i restricció de configuració a un membre ordinari. Sense desbordament
global ni errors JavaScript. No s'ha modificat el pilot ni cap dada econòmica.

## Pressupost de comunitat · base de càlcul

El domini suma imports EUR en cèntims enters i retorna el total amb dos decimals.
Reutilitza la validació monetària existent per partida i admet totals agregats
superiors al límit d'una partida. Les proves cobreixen precisió, cancel·lació,
ordre, límits i rebuig de tota la suma davant una partida invàlida.
La calculadora admet operands amb signe. Les regles d'entrada de partides,
l'exercici i el tractament de la reserva corresponen al model del pressupost.
La persistència, l'API i la pantalla de pressupostos estan pendents.

## Simulador visual de pressupost

Despeses → Pressupost permet simular imports per categoria de la comunitat i
activar una reserva opcional amb percentatge editable. La barra apilada i la
llegenda mostren imports i percentatges sobre el total amb reserva inclosa.
La simulació és temporal. El criteri provisional aplica el percentatge al
subtotal i arrodoneix una vegada al cèntim més proper, amb mig cèntim a l’alça.
Cal confirmar-lo abans de desar pressupostos. Proves de precisió, activació,
límits i imports invàlids, i comprovació amb Chromium a 390 i 1440 píxels.

## Pressupost anual amb historial

Despeses → Pressupost permet desar exercicis anuals, consultar versions, registrar acords i preparar revisions motivades. La composició visual i la reserva opcional es conserven en cada versió. Vegeu ADR 0026. Pendents les derrames, el vincle documental amb les actes i la comparació amb la despesa executada.

## Derrames extraordinàries · simulació

A Despeses → Derrames, l’administració pot provar una regla existent i un calendari de venciments d’imports diferents. L’API valida el calendari i calcula el total per finca. Pendents el desament de l’acord, la consolidació del repartiment i l’emissió de rebuts amb la tria del pagador del mes del canvi de titularitat acordada a l’ADR 0027.

## Rebuts de derrames per finca

Finques → Titularitats → Rebuts de derrames permet registrar manualment un venciment aprovat, revisar el pagador i emetre el rebut. La rectificació explícita conserva les versions anteriors. Pendents la consolidació automàtica del calendari de la derrama i la gestió dels cobraments.

## Acords de derrames amb repartiment consolidat

Despeses → Derrames permet confirmar la simulació revisada i consultar els acords registrats per data de reunió. Cada acord conserva les partides per finca i el calendari global aprovats. Pendent la generació dels venciments individuals i la vinculació amb els rebuts.

## Venciments individuals de derrames

Al detall d’un acord registrat es pot generar i consultar el repartiment per finca de cada venciment. El calendari és immutable i els imports quadren al cèntim tant per venciment com per finca. Queda pendent vincular el venciment individual amb l’emissió del rebut i la tria del pagador.

## Emissió de rebuts des d’un venciment individual

Despeses → Derrames → Acords registrats permet revisar el pagador i confirmar l’emissió per finca des d’un calendari generat. La pantalla mostra els rebuts emesos i el pagador vigent. Els imports zero queden fora de l’emissió. El seguiment del cobrament continua pendent.

## Edició i noms de finca

Les finques tenen una acció de llapis que obre el mateix formulari modal que l’alta amb les dades carregades. Els editors fan servir el diàleg d’escriptori i el panell inferior en mòbil.

Els noms de finca es reserven per comunitat, incloses les finques arxivades. La base de dades rebutja altes i canvis de nom amb la mateixa clau, comparada sense distingir majúscules i ignorant els espais dels extrems. Els duplicats anteriors es poden corregir reanomenant-los des de la taula. [ADR 0028](docs/adr/0028-noms-de-finca.md)

Els noms dels veïns també es reserven per comunitat amb el mateix criteri, inclosos els veïns arxivats. Els duplicats anteriors es poden corregir des del modal d’edició. [ADR 0028](docs/adr/0028-noms-de-finca.md)

## Navegació d’Economia

El menú de comunitat dona accés a Economia amb les pestanyes Despeses, Pressupost, Quotes, Derrames i Banc. Despeses agrupa el registre, el resum i les categories. Banc agrupa extractes i comptes bancaris. Les regles de repartiment s’obren des de l’engranatge de la secció. Els enllaços antics amb `section=expenses` continuen obrint la vista corresponent.

## Quotes ordinàries · simulació mensual

Economia → Quotes permet previsualitzar un venciment de l’exercici aprovat amb la regla de cada partida. Mostra per finca l’import ordinari, la reserva i el seu percentatge sobre el total. Quan el pressupost incorpora un fons de reserva, la simulació requereix dos comptes diferents de la comunitat. Pendents el desament de la configuració, la consolidació dels rebuts, els mandats i les remeses. [ADR 0029](docs/adr/0029-simulacio-quotes-ordinaries.md)

## Quotes ordinàries · configuració per versió del pressupost

Economia → Quotes permet desar els comptes i les regles després de simular i recuperar-los en seleccionar el mateix pressupost aprovat. Cada venciment requereix una data i un càlcul nous. Historial de configuració al servidor amb control de concurrència. Pendents la consolidació d’obligacions, el tractament dels imports ja consolidats en revisions, els rebuts ordinaris, mandats i remeses. [ADR 0029](docs/adr/0029-simulacio-quotes-ordinaries.md)

## Quotes ordinàries · consolidació mensual

Economia → Quotes permet revisar els pagadors, confirmar una única consolidació mensual per comunitat i consultar-ne el detall. La revisió del pressupost preserva allò consolidat i reparteix el saldo pendent per finca. Les situacions amb excés consolidat requereixen una rectificació. Queden pendents els ajustos de la quota consolidada, els mandats i les remeses. [ADR 0029](docs/adr/0029-simulacio-quotes-ordinaries.md)

## Rebuts ordinaris · emissió mensual

A Economia → Quotes → Venciments consolidats es pot confirmar l’emissió
dels rebuts de les finques amb import positiu i consultar-ne l’estat.
Es conserven el desglossament de reserva i el pagador de la consolidació.
L’emissió és atòmica i idempotent. Les rectificacions del rebut es regeixen per l’ADR 0046. Els mandats i els lots SEPA continuen pendents. [ADR 0029](docs/adr/0029-simulacio-quotes-ordinaries.md)

## Extractes · propostes de categoria i resum d’assemblea

Durant la revisió d’un càrrec es pot recordar la categoria de l’emissor
o del concepte bancari. Les regles desades preseleccionen la categoria en preparar una alta.
L’historial unívoc ofereix una proposta que l’administrador pot aplicar. La
confirmació i les comprovacions de duplicats continuen governant l’alta.
El resum de despeses agrupa el període per categoria i es pot imprimir o
desar en PDF amb el navegador. El CSV detallat es conserva. [ADR 0030](docs/adr/0030-categories-extracte-i-resum-assemblea.md)

## Extractes · revisió d’ingressos

- [x] Cercar rebuts de quota i derrama pel mateix import en revisar un ingrés
  i avisar de possibles reimportacions ([ADR 0032](docs/adr/0032-coincidencies-ingressos.md)).
- [x] Conciliació manual parcial i agrupada d’ingressos, estat de cobrament i anul·lació individual amb motiu ([ADR 0033](docs/adr/0033-cobraments-parcials-i-agrupats.md)).

## Economia · devolucions bancàries i impagats

- [x] Vincular un càrrec a una assignació de cobrament, reobrir el saldo del rebut i conservar l’ingrés conciliat.
- [x] Associar una comissió registrada com a despesa separada del mateix compte.
- [x] Consultar rebuts vençuts o retornats amb saldo pendent i cercar per finca o pagador.
- [x] Anul·lar amb motiu i control de saldo i versió ([ADR 0035](docs/adr/0035-devolucions-bancaries.md)).
- [ ] Càrrecs amb comissió inclosa, devolucions agrupades i devolució parcial d’una assignació.

## Economia · conciliació de pagaments de despeses

- [x] Assignar un càrrec a una o diverses despeses i pagar una despesa en diversos terminis.
- [x] Consultar el pendent i l’historial, amb anul·lació individual motivada i protecció contra doble ús del càrrec ([ADR 0036](docs/adr/0036-pagaments-despeses.md)).
- [x] Tresoreria amb saldo de tancament confirmat per compte i moviments conciliats posteriors dels extractes.

## Pressupost · preparació guiada

- [x] Triar l’inici de l’exercici i incloure les categories amb un toc, per arrossegament o en bloc.
- [x] Introduir els imports anuals, distingir el zero explícit de les partides pendents i calcular la reserva opcional.
- [x] Revisar la composició gràfica abans de desar. L’assistent conserva els imports en tornar enrere dins de la mateixa edició. L’aprovació continua separada segons l’ADR 0026.

## Economia · seguiment pressupostari

- [x] Pestanyes de seguiment, planificació i historial de versions.
- [x] Comparar despesa registrada i previsió anual per categoria, amb data de tall, partides no pressupostades, marge i detall paginat.
- [x] Mostrar per separat la reserva prevista i el percentatge de temps transcorregut ([ADR 0037](docs/adr/0037-seguiment-pressupostari.md)).

## Pressupost · preparació de l’exercici següent

- [x] Proposar l’inici de l’exercici següent i copiar opcionalment l’última versió aprovada de l’exercici immediatament anterior.
- [x] Comparar imports aprovats i registrats al pas d’imports i incloure explícitament categories amb despesa sense previsió.

## Pressupost · informe d’assemblea

- [x] Generar l’informe visual d’una versió desada des de Planificació o Historial.
- [x] Comparar imports, reserva i variacions amb l’aprovació de l’exercici anterior, amb tall explícit de la despesa parcial.
- [x] Imprimir o desar en PDF des del navegador amb el mateix circuit que el resum de despeses.

## Pressupost · impacte mensual per finca

- [x] Simular al resum de l’assistent el primer període pendent amb les regles triades per partida, la reserva i les quotes ja consolidades.
- [x] Comparar amb el venciment consolidat anterior i permetre incloure la simulació a l’informe d’assemblea ([ADR 0029](docs/adr/0029-simulacio-quotes-ordinaries.md)).

## Economia · tresoreria per compte

- [x] Consultar el moviment net conciliat per compte, cobraments, pagaments, devolucions, pendents i errors. Distingir la data de l’últim moviment vàlid de l’instant de la importació ([ADR 0038](docs/adr/0038-tresoreria.md)).
- [x] Confirmar saldo i data de tancament per compte amb historial immutable i mostrar per separat el net conciliat posterior. Els indicadors configurables queden per a la fase 4.

## Economia · rectificacions de despeses

- [x] Protegir els originals manuals i d’extracte contra modificacions i esborrats directes a PostgreSQL ([ADR 0017](docs/adr/0017-registre-despeses-eur.md)).
- [x] Rectificar i anul·lar despeses manuals sense pagaments actius ni vincles bancaris, amb motiu, autor, instant i historial immutable. El registre, els informes, les exportacions, la conciliació, el pressupost i el tauler utilitzen la versió vigent ([ADR 0040](docs/adr/0040-rectificacions-despeses.md)).
- [x] Accés des de la fitxa de la despesa als moviments vinculats i al càrrec de cada pagament, inclosos els pagaments desfets. Proves de bloqueig de canvis d’import amb pagaments totals o parcials.
- [x] Rectificar concepte i categoria de despeses pagades parcialment o totalment i de despeses vinculades a extractes. Conservar import, data, vincles i pagaments amb historial de revisions ([ADR 0040](docs/adr/0040-rectificacions-despeses.md)).
- [x] Distingir els abonaments de proveïdors dins de l’exercici i els ajustos d’exercicis anteriors (ADR 0049).

## Economia · revisió agrupada d’extractes

- [x] Agrupar els pendents del compte per emissor i concepte, mostrar propostes, permetre exclusions i confirmar fins a 100 despeses amb auditoria i reintents. Les coincidències, els ingressos i els possibles impagats identificats es revisen individualment ([ADR 0041](docs/adr/0041-revisio-agrupada.md)).


## Continuïtat des del Cloud

- Contrast dels deutors reconstruïts amb l’XML abans de descarregar i identificació de la reconstrucció al detall. Es conserva l’evidència immutable.
- [Proposta de lectura bancària multibanc](docs/adr/0054-sincronitzacio-bancaria-lectura.md), amb BBVA Reconciliation com a candidat. Pendents contracte tècnic, requisits d’accés i cost.
- [P1.3](docs/ECONOMIA-NEXT.md) concreta les dependències dels ingressos sense rebut. La continuació s’ha autoritzat i el primer increment d’altres ingressos està implementat.


## P1.3.1 · Altres ingressos

Classificació manual del disponible bancari sense rebut, amb motiu i
confirmació, històric immutable i anul·lació. Els imports comparteixen
disponible i revisió amb cobraments i abonaments de proveïdors. Hi ha
proteccions de concurrència, permisos, duplicats i exercici tancat.
Tresoreria mostra els altres ingressos inclosos i el tancament conserva un
total separat. El ZIP estàndard afegeix altres-ingressos.csv i la traça,
sense motius ni autors identificables.

Verificació i incidències de proves resoltes al [registre P1.3](docs/ECONOMIA-NEXT.md#registre-de-verificació-de-p131).
26 casos d’API i 46 Angular verificats, build de producció, i18n i recorregut
Chromium en escriptori i mòbil. [ADR 0055](docs/adr/0055-altres-ingressos.md).
Pendents traspassos, comissions i devolucions parcials o agrupades.
