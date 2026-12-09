# ADR 0011 · Model de coeficients per comunitat

Estat acceptat. 6 de desembre de 2026.

## Decisió i abast

Cada comunitat pot configurar Percentage o RelativeWeight. Sense configuració
explícita, el valor és Percentage, versió 0, sense data ni autor de registre.
La primera configuració explícita pot confirmar aquest mateix model. Els canvis
posteriors han de seleccionar un model diferent, amb motiu obligatori.

Percentage representarà percentatges que han de sumar 100% abans d'aplicar
un repartiment. RelativeWeight representarà pesos que es normalitzaran entre
les finques elegibles. Els valors per finca, precisió decimal, arrodoniment,
residus i validació de totals s'implementaran abans d'habilitar els càlculs.
El primer increment només configura el model. Els valors per finca es defineixen
a l’ADR 0012; els repartiments encara no estan habilitats.

El model és independent de les regles de despesa. Aquestes admetran repartiment
per coeficient o a parts iguals, participants i exempcions explícits per finca
i períodes de vigència. Ser un local no implica una exempció automàtica:
serveis com aigua calenta o climatització poden tenir participants diferents.
Les regles aplicables es configuraran segons els acords de cada comunitat.

## Històric, permisos i concurrència

CoefficientPolicyRevision conserva comunitat, ID, versió consecutiva, model,
motiu, actor i instant UTC EffectiveFrom. Cada canvi entra en vigor al registrar-lo;
no hi ha programació ni retroactivitat en aquest increment. Es permeten diverses
revisions en un mateix dia. La consulta vigent és la de versió més alta.
L'instant no pot precedir el d'una revisió anterior.

Només els administradors locals poden consultar/configurar el model i l'historial.
L'administració global per si sola no concedeix aquest permís. El servidor filtra
lectures i comprova pertinença i versió en la mateixa inserció SQL. L'índex únic
CommunityId/Version fa que dues actualitzacions concurrents no puguin guanyar.
Una versió obsoleta retorna 409, sense sobreescriure canvis. Actor i instant
provenen de la sessió i TimeProvider. La ruta inclou CommunityId.

No hi ha operacions d'edició ni eliminació de revisions. Les FK restringeixen
l'eliminació de comunitat/actor. La migració rebutja el rollback si hi ha historial.
Les futures obligacions consolidades conservaran una instantània del model,
revisió, valors i regles aplicats; canviar la configuració no les recalcularà.

## Arquitectura i verificació

El domini protegeix les invariants. CoefficientPolicyService depèn del port
ICoefficientPolicyRepository, identitat, política d'accés i TimeProvider.
Infrastructure implementa el port amb EF/PostgreSQL; l'API només adapta HTTP.
S'utilitzen BaseLogic, BaseRepository i BaseController segons els ADR vigents.

La UI ZardUI separa consulta, configuració i historial, envia la versió llegida
i requereix motiu. Els instants es mostren en la zona de comunitat, amb fallback
UTC explícit. Les proves cobreixen domini, servei amb dobles, permisos, CSRF,
aïllament, revisions concurrents i historial amb PostgreSQL real, i formularis Angular.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
