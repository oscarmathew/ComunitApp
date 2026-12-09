# ADR 0021 · Usuaris de comunitat vinculats a persones

Estat: implementat per a vinculació, invitacions i activació/desactivació.
8 de desembre de 2026. Nomenaments i retirada d’administració comunitària reservats als administradors globals, confirmat per l’usuari.

## Abast global revisat

L’ADR 0024 substitueix les restriccions d’accés local implícit al global
d’aquest ADR: els globals administren totes les comunitats, sense crear persona
ni pertinença local sintètica. Nomenar/retirar administradors locals continua
reservat als globals. Les altres regles de vinculació i auditoria es mantenen.

## Regla confirmada

Una persona de comunitat pot existir sense usuari. Un usuari de comunitat no
pot existir sense una persona ja creada en aquella comunitat. No es creen
comptes per l'alta d'una persona ni per informar-ne el correu. Una persona gran
que no utilitzi l'aplicació conserva fitxa i titularitats sense accés digital.

CommunityMembership identifica l'accés local d'un compte d'Identity i incorpora
PersonId obligatori. FK composta CommunityId/PersonId i índex únic per comunitat
impedeixen persona d'un altre tenant o dos comptes associats a la mateixa
persona. La clau CommunityId/UserId impedeix associar un compte a dues persones
de la mateixa comunitat. La persona del vincle no es reassigna des d'aquesta UI.

Un mateix compte d'Identity pot participar en diverses comunitats, amb una
persona existent en cadascuna. Els comptes de plataforma i el rol global són
separats dels accessos locals: un compte exclusivament global no requereix
persona de comunitat ni rep permisos locals implícits. No es gestionen rols
globals des d'aquesta funcionalitat.

## Gestió local i desactivació

Administració local activa: consultar persones/accessos, convidar una persona,
activar/desactivar accessos d’altres membres ordinaris i revocar invitacions locals.
No es poden modificar els propis permisos ni deixar sense administrador actiu
una comunitat mitjançant aquestes operacions. Els administradors locals no
poden nomenar ni retirar altres administradors, ni desactivar-ne l’accés per
eludir aquesta separació. La gestió local rebutja el camp de rol i protegeix
els accessos administradors tant al servidor com a la UI.

IsEnabled és local a la pertinença. Desactivar conserva persona, compte,
titularitats, rol local anterior i historial, i no bloqueja altres comunitats
ni l'administració global independent. Reactivar conserva el mateix vincle i
rol. Els accessos es comproven a BD; una cookie anterior no concedeix l'accés
revocat. No s'elimina el compte d'Identity compartit.

Filtre EF per pertinences actives a totes les lectures existents i condició
IsEnabled explícita a les autoritzacions de SQL directe. No es recolza la
seguretat només en el filtre. Les consultes de gestió que inclouen desactivats
utilitzen IgnoreQueryFilters amb comprovació explícita d'administrador actiu.
FK Restrict conserva el vincle amb persona encara que l'accés estigui desactivat.

## Invitacions

PersonId obligatori a l'API d'emissió i al constructor de Domain. L'emissor ha
de ser administrador local actiu i la persona ha d'existir i no tenir compte
vinculat, tampoc desactivat. En aquest últim cas cal gestionar l'accés existent.

Correu d'accés explícit, opcionalment preomplert amb el de contacte. Poden ser
diferents; mai s'infereix el vincle per coincidència de correus. L'acceptació
crea la pertinença exacta a PersonId. Si el compte ja està vinculat a una altra
persona de la comunitat, falla sense reassignar ni consumir definitivament
el token. Un compte existent ha d'acceptar amb la seva pròpia sessió.

Hash SHA-256, token privat d'un ús i 72 hores, mantenint el contracte previ.
Crear una invitació nova per a la mateixa persona revoca les anteriors pendents.
Revocar o perdre l'emissor la seva administració impedeix l'acceptació. No hi ha
alta de compte fins a l'acceptació. Correu automàtic i recuperació de contrasenya
continuen pendents; es manté el lliurament manual privat acceptat a l'ADR 0002.

## Transaccions, concurrència i auditoria

Bloqueig assessor de transacció per comunitat compartit entre emissió,
acceptació, revocació i canvis d'accés. Revalidació d'actor, destinatari,
persona i versió al servidor; les escriptures SQL tornen a verificar l'actor.
Control optimista de versió, amb 409 davant de dades obsoletes. No s'actualitzen
persones ni es reassignen identitats per resoldre un conflicte.

CommunityAccessAudit immutable: persona/tenant, tipus i identificador de target,
versió, acció, actor, origen, instant UTC, motiu i estat/rol quan pertoqui.
Fonts Administrator/Invitation amb actor obligatori; Migration/LocalOperator
identifiquen operacions fora de sessió. Les altes i canvis amb el seu historial
comparteixen transacció. Un error d'auditoria desfà també el canvi d'accés.
L'assignació local per terminal també registra revisió; l'assignació global
continua independent. La UI mostra acció, autor, instant i motiu.

Ports/DTOs/FluentValidation i CommunityUserService : BaseLogic a Application.
CommunityUserRepository : BaseRepository<Person> i adaptador d'invitacions a
Infrastructure; controladors BaseController. Identity conserva contrasenyes i
comptes. Identitat/TimeProvider injectats. Sense dependències noves ni accés
creuat entre capes. No-store en les lectures de gestió i en el lliurament del codi.

## Migració en dos passos

1. `20261208214042_PrepareCommunityPersonLinks`: columnes PersonId opcionals
   transitòries, compatibles amb l'esquema anterior. Cal aturar escriptures i
   obtenir una còpia abans de preparar els vincles.
2. Assignar a cada pertinença una persona existent triada explícitament. No
   deduir vincles per noms/correus ni fabricar persones durant la migració.
3. `20261208214503_RequireCommunityPersonAndAccessAudit`: guard de dades prèvia,
   PersonId no nul, FK/unique, estat/versions i auditoria. Si falta un vincle
   correcte, s'atura sense posar un GUID buit ni crear una persona.

Els vincles inicials queden auditats com LegacyLinked. Les invitacions antigues
sense persona es conserven: les pendents es revoquen i totes queden excloses de
l'acceptació. PersonId és nullable en aquest històric, mai a una pertinença.
La presència de vincles o historial impedeix Down; recuperar una versió antiga
requereix una restauració planificada. No s'habilita una app nova sobre l'estat
transitori. El desplegament real necessita un mapa revisat d'usuari/persona.

Només a la previsualització amb dades fictícies, l'operador pot crear fitxes
clarament fictícies per als antics comptes @example.test i preparar-ne els
vincles. Això és preparació explícita del seed de demostració, no comportament
de la migració ni de l'aplicació. Cap titularitat es modifica.

## UI i verificació

Secció Usuaris dins de la comunitat, només administració local. Totes les
persones es mostren en taula, també les que no tenen usuari: Sense usuari,
Invitació pendent/caducada, Actiu o Desactivat. L'editor d'invitació és separat;
no hi ha formulari d'alta per correu sense persona. Acceptar una invitació és
una vista separada disponible també per a comptes existents amb sessió.

ZardUI oficial, densitat, cerca/ordre/paginació, menú al darrer th, refresh al
peu i accions amb icones. Ruta comunitat/persona/vista sense codis a URL.
Canviar de comunitat o vista invalida respostes i codis; un comptador d'operació
impedeix mostrar un codi antic fins i tot si es torna a la mateixa persona.

Tests de Domain/serveis, PostgreSQL real i HTTP: persona obligatòria, unicitat,
aïllament, persona sense compte, invitació vinculada, ús únic, revocació, baixa
immediata, altres comunitats preservades, concurrència d'administradors,
rollback d'auditoria i migració amb mapatge explícit. Angular cobreix modes
separats, cap alta implícita, versions/motius, canvis de context i codis tardans.
Revisió visual en mòbil/escriptori i recorregut d'alta per invitació.

## Nomenaments des de l’administració global

Només un compte amb rol global actual pot nomenar o retirar administradors de
comunitat. Secció global Comunitats → Administradors de comunitat, sobre comptes
ja vinculats a persones de la comunitat. No es creen persones, comptes ni
pertinences des d’aquest flux, ni es concedeix el rol global a cap destinatari.
L’onboarding inicial d’una comunitat sense cap usuari resta un flux pendent.
L’operador del servidor conserva la preparació inicial auditada fora de la web.

Cas d’ús i port separats, CommunityAdministratorService i
ICommunityAdministratorRepository, amb controlador a
/api/platform/communities/{communityId}/administrators. El rol global es
comprova a Application i es revalida a BD en lectures i escriptures; no depèn
de tenir persona o pertinença local. No afegeix permisos locals de finances,
persones o invitacions a l’actor global. Només s’exposen les dades mínimes dels
comptes vinculats per identificar el destinatari del canvi.

Nomenar requereix accés actiu. Retirar l’últim administrador actiu és rebutjat;
cal nomenar el successor abans de retirar l’anterior. Mateix bloqueig per
comunitat que els canvis d’accés/invitacions, versió optimista i motiu obligatori.
Canvi de rol i auditoria AccessChanged atòmics, actor global identificat; no
modifica IsEnabled, PersonId, titularitats ni rols d’altres comunitats. Els
permisos locals canvien a la petició següent, també amb una cookie anterior.

Els càrrecs estatutaris de junta són una funcionalitat independent: ser
president, secretari o vicepresident no concedeix administració de l’app.
