# Decisions d'arquitectura de ComunitAPP

Estat vigent revisat el 8 de desembre de 2026.

| ADR | Abast |
|---|---|
| [0001 · Fonaments](0001-fonaments.md) | Stack, desplegament modular i contractes tècnics |
| [0002 · Identitat i pertinences](0002-identitat-i-pertinenca.md) | Sessions, matriu de permisos, invitacions i aprovisionament |
| [0003 · Finques i repartiments](0003-finques-i-repartiments.md) | Model de finca, aïllament i evolució econòmica |
| [0004 · Clean Architecture](0004-separacio-casos-us.md) | Responsabilitats, ports, dependències i testabilitat |
| [0005 · Classes base](0005-classes-base.md) | BaseController, BaseLogic i BaseRepository |
| [0006 · Escalabilitat i SOLID](0006-escalabilitat-testabilitat-solid.md) | Validació, versions, transaccions, consultes i instàncies múltiples |
| [0007 · Persones i portal](0007-persones-i-portal.md) | Fitxes de persones, permisos i abast del portal del propietari |
| [0008 · Interfície ZardUI](0008-interficie-zardui.md) | Components oficials, tema, accessibilitat i validació visual |
| [0009 · Titularitats amb històric](0009-titularitats-historic.md) | Relació molts a molts, períodes, traçabilitat i permisos |
| [0010 · Rectificació de titularitats](0010-rectificacio-titularitats.md) | Substitució, auditoria immutable, transacció i concurrència |
| [0011 · Model de coeficients](0011-model-coeficients.md) | Model configurable, revisions, permisos i concurrència |
| [0012 · Valors de coeficient](0012-valors-coeficients.md) | Precisió decimal, revisions per finca i canvis de model |
| [0013 · Revisió de coeficients](0013-revisio-coeficients.md) | Totals exactes, instantània consistent i consulta per finca |
| [0014 · Categories de despesa](0014-categories-despesa.md) | Catàleg comunitari, auditoria, noms únics i transaccions |
| [0015 · Navegació per URL](0015-navegacio-per-url.md) | Historial real, restauració de vistes i context autoritzat |
| [0016 · Importació bancària assistida](0016-importacio-extractes-bancaris.md) | CSV, propostes i revisió persistent; XLSX pendent |
| [0017 · Registre EUR i revisió](0017-registre-despeses-eur.md) | Imports exactes, permisos, idempotència i confirmació atòmica |
| [0018 · Perfils CSV per compte](0018-perfils-importacio-csv.md) | Configuració immutable reutilitzable, sense altes automàtiques |
| [0019 · Importació Excel](0019-importacio-xlsx.md) | Lector OOXML acotat, full explícit i normalització compartida |
| [0043 · Registre de rebuts emesos](0043-registre-rebuts.md) | Quotes i derrames amb saldos filtrats, historial de cobraments i CSV acotat |
| [0044 · Detecció assistida d'extractes](0044-importacio-extracte-assistida.md) | Proposta editable de format, files a ignorar i plantilla CSV de reserva |
| [0045 · Eliminació d'extractes pendents](0045-eliminacio-extractes-pendents.md) | Només extractes totalment pendents i sense dependències, amb registre d'auditoria immutable |
| [0046 · Rectificació de rebuts ordinaris](0046-rectificacio-rebuts-ordinaris.md) | Pagador, anul·lació i reemissió explícita amb historial i bloquejos financers |
| [0047 · Traçabilitat econòmica](0047-tracabilitat-economica.md) | Evidència bancària, historials protegits i criteris per revisar exercicis |
| [0048 · Tancament de l’exercici](0048-tancament-exercici.md) | Conciliació completa, pendents identificats, revisió immutable i bloqueig retroactiu |
| [0049 · Abonaments de proveïdors](0049-abonaments-proveidors.md) | Conciliació d’ingressos amb factures pagades i ajustos entre exercicis |
| [0051 · Estat d'alta de la comunitat](0051-estat-alta-comunitat.md) | Progrés desat al servidor, mínims d'activació calculats i activació explícita i definitiva |
| [0052 · Indicadors per exercici](0052-indicadors-exercici.md) | Data de tall, saldo bancari entre saldos confirmats, pendents, errors i possibles duplicats per compte |
| [0053 · Remeses SEPA del pilot BBVA](0053-remeses-sepa-pilot-bbva.md) | Format del pilot, presentació manual i validació bancària |
| [0020 · Consulta i exportació de despeses](0020-consulta-exportacio-despeses.md) | Període, totals exactes i CSV acotat, només lectura |
| [0021 · Usuaris vinculats a persones](0021-usuaris-vinculats-persones.md) | Accés local opcional de persona, invitacions i baixa auditades |
| [0022 · Càrrecs de junta](0022-carrecs-junta-i-historial.md) | President obligatori, esborranys, fotografies immutables i renovacions |
| [0023 · Arxiu de finques i persones](0023-arxiu-finques-persones.md) | Arxiu i restauració suaus, auditats i amb concurrència optimista |
sense persona ni pertinença |
| [0025 · Regles de repartiment](0025-regles-repartiment.md) | Coeficient o parts iguals, participants explícits, residu més gran i exclusió d'arxivades |
| [0031 · Dos factors](0031-autenticacio-dos-factors.md) | TOTP, codis de recuperació i obligatorietat per als globals |

Proposta pendent de confirmació — [0050 · Desplegament del pilot](0050-desplegament-pilot.md).

Els ADR defineixen les regles vigents. El README del projecte conté les ordres
operatives. ROADMAP.md identifica la fase activa i els treballs de producte.

La [matriu de conformitat](../architecture/adr-0006-conformitat.md) conserva
les evidències de verificació i l'abast dels criteris aplicables.
Les condicions dels mòduls futurs s'apliquen abans d'habilitar-los.

Qualsevol canvi d'una regla arquitectònica requereix actualitzar l'ADR afectat,
les proves corresponents i la matriu de conformitat. Les decisions de permisos,
diners, normativa i integracions obertes es confirmen amb l'usuari segons AGENTS.md.
