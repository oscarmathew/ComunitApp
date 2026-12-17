# ComunitAPP · Auditoria d’arquitectura i ordre de treball

**Base revisada** · `main` a `8b3b625`. Revisió estàtica de [producte](../PROJECT.md), [full de ruta](../ROADMAP.md), ADR, controladors, persistència, components Angular i proves seleccionades. «Implementat» vol dir que hi ha codi al repositori. No certifica el desplegament ni l’acceptació del pilot. Les correccions SEPA que l’altre agent estigui fent fora d’aquesta revisió queden per verificar.

## Decisió recomanada

Mantenir oberta la fase 2 fins a demostrar que l’administrador pot explicar un exercici tancat, exportar-lo i resoldre o identificar les excepcions del banc. El circuit ordinari ja permet assajar un any. El següent lliurable econòmic és **consultar i exportar un exercici tancat**. Es pot preparar el disseny de documents privats en paral·lel. El pilot real SEPA té una aprovació independent i una primera finestra el febrer de 2027.

Conservar l’arquitectura actual de [l’ADR 0006](adr/0006-escalabilitat-testabilitat-solid.md). Reutilitzar Angular, API, casos d’ús d’Application i PostgreSQL. Evitar duplicar càlculs al client o crear una segona comptabilitat per als informes. L’[ADR 0034](adr/0034-evolucio-saas-ia.md) situa economia, documents i incidències dins E1. El desplegament real correspon a E2.

## Inventari contrastat

Els noms de controladors corresponen a [src/Api](../src/Api), els components a [frontend/src/app](../frontend/src/app) i les lectures financeres a [Infrastructure/Finance](../src/Infrastructure/Finance).

| Àmbit | Evidència disponible | Límit o següent validació |
|---|---|---|
| Identitat i comunitats | Session, Invitation, CommunityUsers, TwoFactorEnforcement, account-security, password-recovery | Provar lliurament de correu, recuperació i MFA dels perfils privilegiats en preproducció. Separar permisos i càrrecs. |
| Alta de comunitat | CommunitySetup, community-setup, CommunitySetupHttpTests, ADR 0051 | Assistent implementat. Validar els mínims proposats de dades generals, una finca i coeficients vàlids. Comprovar represa i comunitats antigues. |
| Finques, persones, junta i professionals | Ownership, Board, Contact, CoefficientReview, property-details, ADR 0009–0010 | Existeixen titularitats històriques i càrrecs. Assajar canvi de titular amb deute i correcció posterior. No traspassar automàticament deute o mandat. |
| Pressupostos, repartiment i reserva | Budget, AllocationRule, budget-tracking, budget-rollover, assembly-budget, ADR 0026 i 0037 | Hi ha versions, desviacions i dotació opcional. No s’ha acreditat un registre separat de disposicions i saldo del fons. Validar-ne la necessitat. El 12 % del pilot no és un valor universal. |
| Quotes i derrames | Dues, AssessmentReceipt, OrdinaryChanges, receipt-register, ADR 0043 i 0046 | Emissió i registre amb pendents, vençuts i retornats. El registre mostra saldos vigents encara que es filtrin venciments antics. Falta validar si cal estat individual històric o gestió formal de reclamacions. |
| Despeses i proveïdors | ExpensePayments, ExpenseReports, SupplierCredits, expense-corrections, ADR 0036, 0040 i 0049 | Pagaments, rectificacions i abonaments implementats. Verificar ajustos entre exercicis. El directori de professionals no cobreix contractes ni custòdia de factures. |
| Banc i tresoreria | StatementProfiles, StatementGroups, Treasury, Collections, BankReturns, ADR 0033, 0035 i 0038 | Importació assistida, cobraments parcials i agrupats, devolució individual. Falten decisions sobre altres ingressos, traspassos, comissions i retorns parcials o agrupats. |
| Informes i exercici | FinanceDashboard, FinancialIndicators, YearEnd, year-end-review, CSV de despeses, rebuts i pendents | Revisió i tancament definitiu amb acord. Falten selector històric, exportació integral i validació de l’informe de junta. La reobertura excepcional no està definida. |
| SEPA | SepaSettings, SepaMandates, SepaBatches, sepa-order, ADR 0053 | Fins al tancament manual 5.4. [Dues incidències altes i tres mitjanes](SEPA-AUDIT.md) pendents de verificació. El format provat en un banc no acredita acceptació en altres. |
| Documents, contractes i assegurances | Referències d’acord i justificants en operacions | No s’ha localitzat un servei general de custòdia privada. Primera integració proposada amb mandats. |
| Incidències, manteniment i agenda | Contactes, càrrecs, dates i indicadors aprofitables | Pendents els tiquets, seguiment, adjunts, renovacions i recordatoris amb deduplicació. |
| Juntes, portal i comunicacions | Board, assembly-budget i vinculació usuari-persona | Pendents convocatòries, representació, votacions, actes, portal propi i avisos. Validació jurídica abans d’automatitzar efectes. |
| Operació | ADR 0050 i restauració parcial documentada a l’auditoria SEPA | Pendents restauració externa completa, mínim privilegi SQL, reversió, monitoratge, RGPD i autorització de dades reals. |

## Riscos que condicionen el disseny

1. **Dues dates diferents.** [ADR 0043](adr/0043-registre-rebuts.md) dona el pendent actual. [ADR 0048](adr/0048-tancament-exercici.md) conserva el pendent al final de l’exercici. Un pagament de gener pot canviar el primer sense modificar el segon. Etiquetar data i font a totes les sortides.
2. **Límits de la fotografia.** [YearEndRepository](../src/Infrastructure/Finance/YearEndRepository.cs) desa la revisió i el detall. [YearEndLedger](../src/Infrastructure/Finance/YearEndLedger.cs) conserva despeses i rebuts però dels moviments només en desa els identificadors no ignorats. No es pot prometre un historial íntegre llegint només aquest JSON. Distingir dades congelades, esdeveniments traçables i camps que falten en tancaments antics.
3. **Conciliació incompleta.** Una diferència sense saldos confirmats és desconeguda. La data del darrer moviment no acredita cobertura. Una excepció pendent pot impedir tancar segons ADR 0048. Evitar ignorar files per forçar el quadrament.
4. **Drets i dades sensibles.** Un informe agregat pot exposar dades de tercers. Reutilitzar autorització per comunitat al servidor en cada lectura i descàrrega. La revisió externa temporal i l’accés d’un propietari necessiten polítiques pròpies.
5. **Continuïtat.** El ROADMAP barreja entrades històriques i estat actual. Hi ha dos ADR 0032. Citar els fitxers complets en canvis nous i comprovar la implementació abans de refer tasques.

## Encàrrecs per a l’agent de desenvolupament

Actualitzar main sense sobreescriure canvis locals. Llegir [AGENTS.md](../AGENTS.md) i el registre de continuïtat. Treballar amb dades fictícies, un increment per commit, català i castellà. Registrar proves, omissions i decisions pendents al ROADMAP. Els encàrrecs següents són propostes d’ordre de treball. No autoritzen cap regla monetària o permís nou.

### P0 · Verificar SEPA quan arribin els commits de l’agent

Comparar els canvis amb [els casos A1, A2 i M1–M3](SEPA-AUDIT.md). Exigir proves permanents amb dos comptes i dues revisions concurrents. Una ordre obsoleta no ha d’alliberar cap reserva. Verificar reintents, devolució posterior al tancament, canvi de permisos i descàrrega aïllada. Mantenir perfil i banc configurables. Utilitzar la [guia específica](SEPA-NEXT.md) per al pilot.

### P1.1 · Selector d’exercici i detall coherent

Primer canvi independent de SEPA. [FinancialIndicatorsController](../src/Api/FinancialIndicatorsController.cs) ja accepta `start` al resum i a les files. [financial-indicators.ts](../frontend/src/app/financial-indicators.ts) consulta el resum sense aquest paràmetre.

- Reutilitzar els exercicis pressupostaris disponibles per comunitat. Conservar la selecció inicial del servidor. Passar la mateixa data d’inici a resum, detall i paginació. Reiniciar pàgina i selecció en canviar de comunitat. Descartar respostes antigues.
- Mostrar període, tall i estat. Diferenciar absència de dades i zero. Provar exercici no natural, exercici tancat, sense pressupost, canvi ràpid, accés revocat i exercici d’una altra comunitat. Seguir [ADR 0052](adr/0052-indicadors-exercici.md).

### P1.2 · Exportació anual en dos increments

1. Elaborar una taula camp → origen → data de referència → permisos. Comprovar en PostgreSQL quins canvis, anul·lacions, exclusions i identificadors es poden reconstruir. Fer una prova de lectura amb tancament antic, any buit i ajust d’exercici anterior. Documentar mancances abans de decidir migracions.
2. Proposar al pilot un fitxer amb resum, despeses, rebuts, moviments i traça, separant els esdeveniments posteriors. Començar pels exercicis tancats i els permisos vigents de consulta anual. Validar camps personals i format abans d’exposar la descàrrega. Generar al servidor, sense IBAN complets, amb imports exactes i protecció contra fórmules si s’utilitza CSV. Detectar dades absents sense inventar zeros.
3. Provar que els totals de detall coincideixen amb la revisió desada. Una factura de 20 € pagada amb 10 € al desembre i 10 € al gener ha de continuar amb 10 € pendents al desembre. Reexportar després d’una rectificació posterior i verificar els mateixos totals històrics. Provar denegació entre comunitats, revocació i absència de memòria cau compartida.

### P1.3 · Excepcions i assaig anual

Preparar primer exemples per decidir amb el responsable. Mantenir el tancament definitiu actual mentre no s’aprovi una excepció.

| Cas fictici | Resultat a verificar o decisió necessària |
|---|---|
| Ingrés de 150 € amb 100 € imputats | Els rebuts reflecteixen 100 €. Els altres 50 € queden pendents fins a definir-ne la classificació. |
| Traspàs entre dos comptes | Decidir vinculació de les dues files, dates diferents i comissió. Provar que el principal no infla ingressos ni despeses globals. |
| Factura pagada de 300 € i abonament de 40 € | Mateix exercici, despesa neta de 260 €. Entre exercicis, verificar l’ajust segons ADR 0049. |
| Devolució agrupada o parcial | Definir repartiment, comissions i saldo disponible. Exigir revisió manual abans de tornar a cobrar. |
| Canvi de titular amb rebut vençut | Contrastar finca, pagador històric, titular actual, mandat i permisos. Escalar qualsevol decisió sobre responsabilitat del deute. |

Repetir l’[assaig ja documentat](../ROADMAP.md#assaig-del-circuit-econòmic-amb-una-comunitat-fictícia) amb 96 rebuts, pressupost de 1.920 €, despesa de 60 €, pendent de cobrament de 22,50 € i saldo bancari de 1.837,50 €. Comparar la nova exportació amb el tancament, el registre i la tresoreria a la mateixa data. Afegir els casos nous en escenaris separats per conservar la referència.

### P2 · Documents i operativa

- Preparar un ADR amb opcions de custòdia, cost, còpia i restauració conjunta de base, fitxers i claus. Definir qui pot adjuntar, llegir, revocar i conservar cada classe documental. Confirmar política i proveïdor abans d’implementar.
- Primer cas vertical proposat amb un mandat fictici. Validar mida, contingut, accés privat, integritat, traça i restauració. Provar dues comunitats, permís revocat i document substituït. Preservar referències històriques.
- Reutilitzar després per a factures, acords i incidències. Connectar tiquets amb contactes existents. Posposar automatitzacions, signatura i portal fins a concretar permisos i requisits.

## Quan donar per acabada l’economia del pilot

- [ ] Informe anual acceptat i exportació reproduïble amb totals, origen, data i historial verificats.
- [ ] Excepcions bancàries del pilot cobertes o amb procediment aprovat que permeti tancar sense ocultar diferències.
- [ ] Mínims d’alta, reserva, saldos individuals i tractament entre exercicis validats o delimitats explícitament.
- [ ] Assaig anual repetit, aïllament i revocació provats, evidències revisades pel responsable.

La superació d’aquests punts permet proposar el tancament funcional de la fase 2. Els requisits de SEPA, operació i autorització real continuen vigents per separat.
