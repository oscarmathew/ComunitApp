# ADR 0018 · Perfils de columnes CSV per compte

Estat: implementat. 8 de desembre de 2026.

## Abast

L'ADR 0016 preveu formats reutilitzables. L'administració local pot desar amb
nom la configuració de columnes d'un compte i aplicar-la explícitament en una
importació posterior. Els permisos són els del registre econòmic de l'ADR 0017;
l'administració global per si sola no concedeix accés a aquests perfils.

Primera iteració: crear, cercar, paginar i consultar perfils immutables.
Nom únic, sense distingir majúscules, dins de comunitat/compte. El mateix nom
pot existir en altres comptes. Un format modificat es desa amb un nom nou;
no hi ha sobreescriptura, edició ni eliminació en aquest increment.

## Arquitectura i dades

`CsvStatementLayout` és un valor immutable de Domain: separador CSV, format
de data, separador decimal, columnes obligatòries/opcionals, signe i capçalera.
Valida rangs, columnes diferents i exclusió entre import únic i càrrec/abonament.
El lector CSV i els perfils comparteixen aquestes invariants; la precisió EUR/2
i els límits de lectura continuen aplicant-se al fitxer.

`StatementImportProfile` encapsula comunitat, compte, identificador, nom i
nom normalitzat, layout, versió de format 1, EUR i actor/instant UTC de creació.
No inclou fitxers, noms de fitxer, continguts de files, IBAN, confirmació EUR,
categories, regles de classificació ni decisions econòmiques.

Application defineix DTOs, FluentValidation, `IStatementProfileRepository` i
`StatementProfileService : BaseLogic`. Identitat i TimeProvider injectats.
Infrastructure implementa BaseRepository, amb layout JSONB convertit a valor
de Domain, FK composta al compte, unicitat i índex per llista acotada.
La validació de negoci és a Domain; PostgreSQL comprova estructura/mida JSON,
nom, format i moneda. La serialització JSON és detall d'Infrastructure.

Escriptura en transacció, advisory lock per comunitat i permisos revalidats
al SQL de l'INSERT. Mateix requestId, compte, nom, configuració i actor retorna
el perfil existent amb la seva auditoria; qualsevol canvi sota el mateix ID
retorna conflicte. Nom duplicat retorna error de validació. L'accés directe
comprova comunitat, compte i administració local. No s'exposen entitats EF.
La migració és additiva; Down es bloqueja si hi ha perfils per preservar dades.

## Flux de UI

Component específic amb controls oficials ZardUI dins de la importació CSV.
Cerca i selector amb pàgines de deu perfils; seleccionar no aplica ni importa.
«Aplica el perfil» rellegeix el detall autoritzat i omple els controls editables.
Conserva el fitxer seleccionat i obliga a confirmar EUR novament. La confirmació
no es desa al perfil. Canviar de compte també invalida aquesta confirmació.

«Desa el perfil» només desa configuració: funciona sense fitxer i sense haver
confirmat EUR. Una clau de reintent es conserva davant errors de xarxa i canvia
si canvia la petició. No s'envien despeses, extractes o decisions de revisió.

Les respostes de l'anterior compte/comunitat o d'un component destruït es
descarten. Si s'han canviat manualment les columnes mentre es carregava un
perfil, no se sobreescriuen: cal tornar-lo a aplicar. Noms i seleccions es
netegen en canviar de context. No es desen dades bancàries a URL/localStorage.

Importar continua enviant un snapshot explícit de columnes. El lot conserva
l'empremta existent de mapping/versionat/EUR/escala; el nom o ID del perfil
no altera la identitat d'un mateix fitxer/configuració ni reinicia revisions.
El parser torna a validar el format contra cada fitxer. No s'afegeixen regles
específiques d'un banc, detecció silenciosa ni efectes econòmics automàtics.
L'ADR 0044 afegeix una detecció explícita i editable que només omple el formulari.
Els perfils de versió 1 assumeixen zero files ignorades. Si s’ignoren entre 1 i 1.000 files, es desa la versió 2 amb `SkipRows`. Els perfils existents es mantenen immutables.

## Verificació i pendents

Proves de layout, validació abans de persistir, auditoria injectada, permisos,
àmbit de compte, unicitat, reintents, concurrència, paginació i rollback.
HTTP real amb CSRF i denegació a membres; tests Angular de recuperació,
precàrrega completa, reintents, confirmació EUR i respostes antigues.
Revisió visual i recorregut de navegador en escriptori i mòbil amb dades fictícies.

XLSX està implementat segons ADR 0019 i reutilitza les columnes dels perfils,
sense desar el full ni utilitzar el separador CSV. Gestió de revisions/arxiu
de perfils, rectificacions i conciliació resten pendents. Un perfil és configuració reutilitzable; no certifica que un extracte
sigui correcte ni substitueix la revisió manual.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
