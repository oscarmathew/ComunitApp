# ADR 0022 · Càrrecs de junta, esborranys i renovacions

Estat: implementat. Criteri confirmat per l’usuari el 8 de desembre de 2026.

## Abast i permisos

Configuració → Càrrecs de junta, gestionat per administradors locals actius.
Una persona pot tenir diversos càrrecs; cada càrrec té com a màxim un titular
per versió de junta. Les persones són fitxes existents de la comunitat, tinguin
usuari o no. No es creen comptes ni es concedeixen permisos tècnics per un
nomenament. Administradors globals sense pertinença local no gestionen juntes.
Els nomenaments d’administradors de l’app continuen reservats als globals
(ADR 0021), independentment dels càrrecs de president, secretari, etc.

El president és un càrrec incorporat estable, obligatori i no eliminable ni
reanomenable. Els altres càrrecs es defineixen per comunitat, amb identificador
estable i nom únic dins de la configuració. Es poden afegir, reanomenar i retirar
en preparar una junta. El mateix identificador en una versió posterior conserva
la continuïtat del càrrec encara que canviï el seu nom. Retirar-lo no elimina
cap versió anterior. Límit operatiu de 100 càrrecs per versió, inclòs president.

## Versions completes i vigència

BoardRevision és una fotografia immutable de la junta completa: versió per
comunitat, estat d’esborrany/confirmada, data civil d’inici, actor, instant UTC,
motiu i BoardSeats. Cada BoardSeat fixa càrrec/nom i persona assignada opcional.
Els noms de càrrec són històrics; el nom de persona es resol des de la seva fitxa,
conservant sempre el seu identificador. No s’infereixen persones per correu.

Un esborrany pot deixar la presidència vacant. Confirmar exigeix exactament un
càrrec de president amb persona. Els altres càrrecs poden quedar vacants. Una
comunitat nova comença sense junta confirmada: el panell incorpora president a
la preparació inicial, sense inventar titulars ni crear dades per una lectura.

La junta vigent és l’última versió confirmada, encara que després es desi un
esborrany. Preparar reprèn l’últim esborrany o copia la junta vigent. Confirmar
registra la fotografia completa i substitueix la junta anterior com a vigent.
Desar un esborrany no canvia els titulars vigents. Cada confirmació, també quan
repeteix persones, registra una renovació; no s’actualitza la fotografia antiga.

Data d’inici DateOnly, sense conversió a instant. Els esborranys poden planificar
una data futura. Una confirmació té data no futura segons la zona de comunitat
i no anterior a l’última junta confirmada. Es permeten renovacions el mateix dia;
versió i instant UTC en mantenen l’ordre. No s’inventa cap termini estatutari,
caducitat automàtica, dret de vot, representació ni efecte jurídic. El registre
històric no és un càlcul de mandats legals.

## Clean Architecture i integritat

Domain: BoardRevision i BoardSeat amb constructors/regles i cap setter públic.
Application: BoardService, validació FluentValidation, DTOs i port IBoardRepository.
Infrastructure: BoardRepository derivat de BaseRepository, EF/PostgreSQL.
API: BoardController derivat de BaseController, protecció CSRF i no-store.
UI: Angular standalone/Signals/Reactive Forms amb ZardUI oficial existent.

Versionat optimista sobre totes les versions (incloses les d’esborrany), 409 si
el formulari és obsolet. Bloqueig assessor de transacció per comunitat compartit
amb gestió d’accessos; permisos i persones es revaliden dins de la transacció.
INSERT de metadades amb guard SQL d’administració local activa. Metadades i
càrrecs comparteixen transacció; si falla un càrrec es desfà tota la versió.

FK composta comunitat/versió i comunitat/persona, unicitat de versió, de càrrec
i de nom normalitzat per versió. Un índex parcial limita president a un per
versió. Un trigger diferit exigeix una fotografia completa amb president i,
si és confirmada, persona assignada. No depèn només del formulari ni d’EF.
Triggers impedeixen UPDATE/DELETE de versions i càrrecs. FK Restrict conserva
les persones de l’històric. La migració Down es bloqueja si hi ha historial.
Cap seed de persones, comptes ni càrrecs assignats a comunitats existents.

## UI i consultes

Vistes separades de junta vigent, preparació, alta/nom de càrrec, selecció de
persona, historial paginat i detall històric de només lectura. Selecció de
persones amb cerca/paginació al servidor, sense truncar un catàleg a la primera
pàgina. La mateixa persona es pot seleccionar per a diversos càrrecs.

Taules en mòbil i escriptori amb scroll local, densitat, opcions al darrer th i
refresh al peu. Historial ordenat per versió descendent; càrrecs amb president
primer i després nom. Les vistes no modifiquen dades en llegir. URL només amb
comunitat i mode/identificador, sense noms, motius ni contingut de formulari.
Navegació descarta operacions/lectures tardanes i neteja dades en canviar de
comunitat. Els subpanells d’edició conserven el treball en memòria; una recàrrega
recupera l’últim esborrany desat, no desa canvis implícitament.

## Actes i documents · pendent explícit

Quan existeixi el mòdul de documents, cada nomenament podrà enllaçar-se amb
l’acta emmagatzemada que l’aprova. BoardRevision.Id i BoardSeat.RoleId ofereixen
un destí estable i acotat per comunitat. La futura relació serà privada,
autoritzada i auditada, sense sobreescriure les fotografies històriques.
No s’afegeix ara un identificador de document lliure, una URL ni actes fictícies.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
