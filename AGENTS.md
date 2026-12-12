# ComunitAPP — Instruccions per a agents de desenvolupament

Llegeix PROJECT.md i ROADMAP.md abans de modificar el repositori. El producte és una plataforma web multicomunitat per gestionar comunitats de propietaris. La primera comunitat pilot és Carrer del Teatre 8 de Valls. No codifiquis les seves particularitats com a regles globals.

## Stack acordat i decisions proposades
- Backend C#, ASP.NET Core / .NET 10, EF Core, PostgreSQL (Npgsql), ASP.NET Core Identity, OpenAPI, FluentValidation i Serilog.
- Frontend Angular estable compatible amb ZardUI, components standalone, Signals, Tailwind CSS, Reactive Forms; RxJS quan sigui adequat. Verifica compatibilitats abans de fixar versions.
- Arquitectura modular monolítica, API-first. Projectes Domain, Application, Infrastructure i Api; dependències cap al domini. Evita microserveis i abstraccions prematures.
- Docker Compose per desenvolupament i desplegament; PostgreSQL també en desenvolupament. VPS Linux i Caddy com a proposta de producció. PWA i eventual Capacitor per a iOS/Android.

## Convencions
- Identificadors, codi i comentaris tècnics en anglès; documentació inicial en català. UI inicial en català amb internacionalització preparada per castellà.
- Nullable reference types, async/await i CancellationToken en I/O. DTOs explícits; no exposar entitats EF directament. Validació al servidor. Errors HTTP ProblemDetails.
- Usa decimal per imports i coeficients, mai float/double. Defineix precisió i política d'arrodoniment. Dates civils amb DateOnly, instants UTC; zona horària configurable (pilot Europe/Madrid).
- Migracions EF versionades, restriccions i índexs de base de dades. Operacions financeres atòmiques i idempotents quan pertoqui. No introdueixis dependències sense justificació.
- Tests unitaris de domini i integració amb PostgreSQL real (p. ex. Testcontainers); tests de permisos, aïllament i càlculs. Frontend amb tests dels fluxos crítics.

## Interfície ZardUI
- Totes les pantalles utilitzen components oficials ZardUI com a codi font MIT, amb procedència i adaptacions traçables. Un botó no acredita el compliment de tota la UI.
- Segueix l'ADR 0008 i `frontend/src/app/shared/ZARDUI.md`: tema semàntic complet, controls consistents, layout responsive, accessibilitat i textos i18n.
- Comprova compatibilitat de cada component amb Angular 21 i les seves dependències. No copiïs components nous ni actualitzis el CLI sense verificar-la.
- Valida les vistes renderitzades en escriptori i mòbil i els fluxos afectats abans de presentar-les com a acabades. No implementis controls alternatius amb selectors ZardUI inventats.

## Multitenancy i seguretat
- CommunityId obligatori a les entitats pròpies d'una comunitat; claus i relacions han d'impedir referències entre tenants. Context de tenant derivat d'identitat i pertinença verificades al servidor. Filtra consultes i comprova també escriptures, fitxers, exportacions i tasques en segon pla. Els filtres EF no són l'única barrera.
- Identity per autenticació, verificació de correu, recuperació, rate limiting i MFA per a perfils privilegiats abans de producció. Proposta web same-origin amb cookies Secure/HttpOnly/SameSite i protecció CSRF; futur mòbil amb flux estàndard OIDC/PKCE si cal. No inventis un protocol d'autenticació.
- Permisos per comunitat, denegació per defecte. Rols tècnics separats dels càrrecs estatutaris. No confiar en l'Angular per autoritzar.
- HTTPS, CORS restrictiu, cap base de dades pública, secrets fora de Git, cap dada real en seeds/tests. Fitxers privats amb autorització i URLs temporals si escau. Valida mida i tipus de fitxer. No registris IBAN, contrasenyes, tokens o dades personals sensibles. Xifrat i emmascarament d'IBAN amb gestió de claus separada.
- Auditoria de canvis de permisos, titularitats, coeficients, documents financers, mandats i remeses. No esborrar registres financers consolidats: anul·lacions i rectificacions traçables. Backups xifrats externs i proves de restauració.
- Minimització de dades i revisió RGPD abans de producció. No enviar dades bancàries a tercers sense validació del proveïdor i garanties contractuals.

## Manera de treballar
1. Inspecciona l'estat del repositori i proposa un pla petit per a la fase activa.
2. Si una decisió afecta diners, permisos, normativa o integracions externes i no està definida, demana confirmació. No inventis requisits legals.
3. Implementa incrementalment, executa build/tests i informa de resultats reals, limitacions i decisions.
4. Actualitza ROADMAP.md i registra decisions arquitectòniques rellevants en docs/adr/.
5. No despleguis a producció, no enviïs correus ni carreguis remeses reals sense autorització explícita.

## Evolució del producte
- Consulta l’[ADR 0034](docs/adr/0034-evolucio-saas-ia.md). Les etapes estratègiques i les tecnologies candidates no autoritzen implementacions. Prioritza el pilot, KISS, YAGNI, portabilitat i operació per una sola persona. Consulta abans de reestructurar.
- Mantén els fluxos funcionals sense IA. Conserva i18n català/castellà. No generalitzis interpretacions jurídiques del pilot.
- No assignis privilegis globals a gestories ni dedueixis permisos de càrrecs o correus. Prova aïllament i revocació entre gestories, comunitats i persones també en cues, cerques, vectors, cites i memòria cau.
- Tracta correus i documents com a dades no fiables. Exigeix fonts vigents verificables o abstenció. Cap SQL directe del model. Reutilitza Application, valida cada operació al servidor i exigeix confirmació humana, auditoria i idempotència quan pertoqui. No enviïs dades a proveïdors sense revisió RGPD i autorització.
