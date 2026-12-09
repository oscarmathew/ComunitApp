# ADR 0009 · Titularitats amb històric

Estat acceptat i implementat per al primer increment. 5 de desembre de 2026.

## Relació molts a molts

Una persona pot ser titular de diverses finques, tant habitatges com locals.
Una finca pot tenir diversos titulars simultàniament. Ownership vincula Person
i Property dins d'una comunitat; les claus foranes inclouen CommunityId i
impedeixen enllaços entre comunitats. Person conserva l'abast de l'ADR 0007.

Cada període és un registre propi amb identificador immutable. Una mateixa
persona pot tornar a ser titular de la mateixa finca amb un període posterior.
No hi ha unicitat global per persona ni per finca.

## Vigència i preservació

ValidFrom i ValidTo són dates civils DateOnly. ValidTo és opcional i representa
l'últim dia inclòs. Un període d'un dia és vàlid. Sense data final, el període
no té límit superior. L'alta demana persona i data inicial i admet una data
final opcional. Això permet registrar un període històric tancat després
d'haver registrat el període vigent, sempre que no se superposin.

La finalització registra la data final amb la versió llegida. No modifica la
persona, la finca ni la data inicial. Una titularitat finalitzada no es torna
a obrir ni se sobreescriu. No s'exposa una operació d'esborrat.

El mateix vincle comunitat/finca/persona no pot tenir períodes superposats
entre registres no rectificats.
Aquesta regla no impedeix que persones diferents siguin copropietàries de la
mateixa finca. PostgreSQL aplica una exclusió GiST amb daterange inclusiu i
btree_gist, també sota insercions concurrents. Els períodes consecutius poden
començar l'endemà de la finalització anterior.

## Autorització i traçabilitat

La consulta, alta i finalització requereixen administració local segons els
permisos de persones i titularitats ja confirmats. L'administració global per
si sola no concedeix consulta de dades personals. El portal propi segueix pendent.

Les sentències SQL comproven comunitat i administració. L'alta comprova també
l'existència de persona i finca dins de la comunitat. La finalització comprova
versió, període obert i dates. Un recurs inaccessible retorna 404; un solapament,
una finalització repetida o una versió obsoleta retornen 409.

CreatedByUserId/CreatedAt es fixen amb el compte autenticat i TimeProvider UTC.
EndedByUserId/EndedAt registren l'actor i instant de finalització. Els camps
d'origen es conserven; la finalització i la seva traçabilitat s'escriuen en la
mateixa actualització atòmica. Per a les dues operacions actuals, aquests camps
conserven tots els canvis del període. En una alta amb data final, els dos
parells d'auditoria corresponen al compte i instant actuals de registre i es
desen en la mateixa inserció. No representen l'instant històric de transmissió
de la propietat, expressat per les dates civils. Les rectificacions utilitzen un registre addicional traçable i una substitució
segons l’[ADR 0010](0010-rectificacio-titularitats.md).

La titularitat no crea comptes ni vincula automàticament correus amb usuaris.
Els percentatges de copropietat, els coeficients, els drets de vot, l'usdefruit,
les obligacions econòmiques i la representació s'incorporaran amb les seves
regles específiques. Aquest registre no n'automatitza els efectes.

## Arquitectura i UI

Ownership encapsula invariants a Domain. OwnershipService coordina ports,
validació i permisos a Application. OwnershipRepository implementa persistència
i garanties PostgreSQL. OwnershipController hereta BaseController i protegeix
les escriptures amb CSRF. Les dependències continuen segons ADR 0004–0006.

La UI s'obre des de Finques → Titularitats i reutilitza ZardUI. Consulta,
alta i finalització són modes excloents. El selector de persones té cerca i
paginació. La llista utilitza una taula en totes les amplades, amb
desplaçament horitzontal local quan calgui, segons el patró de l’ADR 0008. Les dates civils es formaten amb Intl i zona UTC per
preservar el mateix dia independentment de la zona del navegador.

La vista de titularitats es carrega sota demanda amb Angular defer, mantenint
el pressupost inicial de build. Els tests de components que inclouen defer
compilen els components abans de crear el fixture.

## Migració i verificació

OwnershipHistory crea la taula, les claus compostes, els índexs i les restriccions.
Instal·la btree_gist a public; la connexió de migracions necessita els permisos
corresponents. Un bloqueig assessor transaccional serialitza la instal·lació
de l'extensió compartida. El rollback conserva l'extensió perquè altres esquemes
poden utilitzar-la. L'exclusió temporal es defineix amb SQL versionat; qualsevol
canvi posterior d'aquests camps ha de preservar-la explícitament.

Proves: invariants, validació, actor i temps controlats, permisos, FK entre
tenants, relació molts a molts, límits inclusius, paginació, versions, carreres
d'inserció/finalització, CSRF, HTTP i navegador real. Vegeu ROADMAP.md.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
