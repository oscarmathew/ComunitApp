# ADR 0010 · Rectificació traçable de titularitats

Estat acceptat i implementat. 6 de desembre de 2026.

## Abast i permisos

L'usuari autoritza corregir la persona o les dates d'una titularitat errònia,
amb motiu obligatori, actor, instant, preservació de l'original i controls de
versió i solapament. El permís és l'administració local ja acordada per a les
titularitats. Membres ordinaris i administradors globals sense administració
local no consulten ni modifiquen aquestes dades.

No s'implementen coeficients, repartiments, càrrecs ni efectes jurídics.

## Substitució amb original preservat

Una rectificació crea una Ownership nova dins de la mateixa comunitat i finca.
L'original conserva persona, dates i auditoria de registre/finalització.
Només s'incrementa la versió i es marca IsSuperseded. Un registre rectificat
no es finalitza ni es rectifica una segona vegada; les correccions posteriors
actuen sobre el seu substitut. El resultat forma una cadena de substitucions.
Una rectificació sense canvis de persona o dates es rebutja.

La taula OwnershipCorrections és un registre append-only de cada substitució:
identificadors original/substitut, versió original utilitzada, motiu obligatori
retallat de fins a 1.000 caràcters, actor i instant UTC de TimeProvider.
Els noms de persona es capturen com a instantània. També es captura la data
final inicial del substitut, perquè finalitzar-lo posteriorment no reescrigui
allò que es va registrar en la rectificació. Les dates originals són immutables
una vegada marcat l'original; els identificadors de persona i finca es conserven.

No s'exposen esborrats ni edicions d'auditoria. Les obligacions econòmiques
consolidades futures mantindran les seves instantànies; aquesta correcció no
les haurà de modificar retroactivament.

## Garanties de persistència

Una única transacció conté:

1. Marcat de l'original amb comunitat, finca, administració, versió esperada,
   estat no rectificat i coherència temporal de l'auditoria dins del SQL.
2. Alta del substitut, comprovant persona i finca dins de la comunitat i el
   permís al servidor. S'aplica l'exclusió temporal GiST.
3. Inserció de l'esdeveniment d'auditoria amb nova comprovació d'administració.
4. Commit. Qualsevol error o conflicte desfà totes les operacions.

Les claus foranes de l'auditoria inclouen comunitat, finca i identificador de
la titularitat. Un original té un únic substitut i un substitut prové d'un
únic original. S'utilitza una clau alternativa CommunityId/PropertyId/Id a
Ownership per reforçar aquest límit a PostgreSQL.

L'exclusió EX_Ownerships_Period només considera registres no rectificats.
Les dates continuen sent inclusives segons ADR 0009. Els originals rectificats
es poden consultar com a historial, però no s'han d'utilitzar per determinar
la titularitat corregida ni en futurs càlculs.

Dues rectificacions de la mateixa versió, o una rectificació i una finalització
concurrents, només permeten una escriptura. Conflictes de versió, solapaments i
registres ja rectificats retornen 409; recursos inaccessibles, 404; validacions,
400 amb codis estables. L'original roman intacte si el substitut no és vàlid.

## Arquitectura i contractes

Ownership i OwnershipCorrection encapsulen les invariants. OwnershipService
coordina validació i ports a Application. OwnershipRepository implementa la
transacció a Infrastructure; el controlador només adapta HTTP amb BaseController
incloent CSRF. Les regles d'arquitectura anteriors continuen vigents.

- POST /api/communities/{communityId}/properties/{propertyId}/ownerships/{id}/corrections
  rep persona, dates, motiu i versió. Retorna l'identificador del substitut.
- GET /api/communities/{communityId}/properties/{propertyId}/ownerships/corrections
  proporciona auditoria paginada amb les instantànies.
- Les lectures de titularitats inclouen IsSuperseded i continuen conservant
  els originals per a consulta històrica.

## UI i operació

Rectifica obre un mode propi amb dades preemplenades i motiu obligatori.
La persona original es conserva al selector encara que no sigui a la primera
pàgina de persones. Crear, rectificar, finalitzar i consultar auditoria són
modes excloents; cancel·lar no escriu. Els originals es mostren amb la marca
Rectificada i sense accions de mutació.

L'historial mostra dades originals/rectificades, motiu, autor i instant en la
zona horària de la comunitat. Si el navegador no reconeix una zona admesa pel
servidor, es mostra UTC explícitament. Components ZardUI i disseny responsive
segons ADR 0008. Els textos s'extreuen amb Angular i18n.

La migració OwnershipCorrections preserva els registres anteriors i actualitza
l'exclusió temporal. El rollback es bloqueja abans d'alterar dades si ja hi ha
rectificacions, per evitar perdre l'auditoria o restaurar una exclusió incompatible.
Cal desplegar la migració i l'API de manera coordinada: clients anteriors no
interpreten IsSuperseded i no són aptes per determinar l'estat corregit.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
